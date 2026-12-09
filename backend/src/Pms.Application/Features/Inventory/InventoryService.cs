using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;

namespace Pms.Application.Features.Inventory;

/// <summary>Rooms of one type on one night: sellable rooms, rooms sold, rooms held for groups.</summary>
public record InventoryCell(DateOnly Date, RoomType RoomType, int Total, int Sold, int Held)
{
    public int Available => Math.Max(0, Total - Sold - Held);
}

/// <summary>
/// Room-type inventory: what can still be sold on each night once confirmed
/// reservations and the unpicked rooms of group blocks are taken out. Used by the
/// front desk, the booking engine and the channel manager so they all agree.
/// </summary>
public interface IInventoryService
{
    Task<IReadOnlyList<InventoryCell>> GetAsync(DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>
    /// Throws a <see cref="ConflictException"/> when one more room of this type cannot
    /// be sold on every night of the stay (a group booking may use its own block).
    /// </summary>
    Task EnsureSellableAsync(RoomType type, DateOnly checkIn, DateOnly checkOut, Guid? groupBlockId,
        Guid? excludeReservationId, CancellationToken ct = default);

    /// <summary>The cheapest free room of a type over the stay, if any.</summary>
    Task<Room?> FindFreeRoomAsync(RoomType type, DateOnly checkIn, DateOnly checkOut, CancellationToken ct = default);
}

public class InventoryService(IApplicationDbContext db) : IInventoryService
{
    public async Task<IReadOnlyList<InventoryCell>> GetAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var snapshot = await LoadAsync(from, to, null, ct);
        var cells = new List<InventoryCell>();
        foreach (var type in Enum.GetValues<RoomType>())
            for (var day = from; day < to; day = day.AddDays(1))
                cells.Add(snapshot.Cell(type, day, null));
        return cells;
    }

    public async Task EnsureSellableAsync(RoomType type, DateOnly checkIn, DateOnly checkOut, Guid? groupBlockId,
        Guid? excludeReservationId, CancellationToken ct = default)
    {
        var snapshot = await LoadAsync(checkIn, checkOut, excludeReservationId, ct);
        for (var day = checkIn; day < checkOut; day = day.AddDays(1))
        {
            // A group reservation first consumes its own block.
            if (groupBlockId is Guid g && snapshot.RemainingInBlock(g, type, day) > 0) continue;
            var cell = snapshot.Cell(type, day, groupBlockId);
            if (cell.Available < 1)
                throw new ConflictException(cell.Held > 0
                    ? $"No {type} room left to sell on {day:yyyy-MM-dd}: the remaining rooms are held for groups."
                    : $"No {type} room left to sell on {day:yyyy-MM-dd}.");
        }
    }

    public async Task<Room?> FindFreeRoomAsync(RoomType type, DateOnly checkIn, DateOnly checkOut, CancellationToken ct = default) =>
        await db.Rooms
            .Where(r => r.Type == type && r.Status != RoomStatus.OutOfService)
            .Where(r => !db.Reservations.Any(res =>
                res.RoomId == r.Id &&
                Reservation.BlockingStatuses.Contains(res.Status) &&
                res.CheckIn < checkOut && res.CheckOut > checkIn))
            .OrderBy(r => r.PricePerNight).ThenBy(r => r.Number)
            .FirstOrDefaultAsync(ct);

    private async Task<Snapshot> LoadAsync(DateOnly from, DateOnly to, Guid? excludeReservationId, CancellationToken ct)
    {
        var rooms = await db.Rooms.Select(r => new RoomRow(r.Id, r.Type, r.Status)).ToListAsync(ct);
        var typeOf = rooms.ToDictionary(r => r.Id, r => r.Type);

        var stays = await db.Reservations
            .Where(r => Reservation.BlockingStatuses.Contains(r.Status) && r.CheckIn < to && r.CheckOut > from
                        && (excludeReservationId == null || r.Id != excludeReservationId))
            .Select(r => new { r.RoomId, r.GroupBlockId, r.CheckIn, r.CheckOut })
            .ToListAsync(ct);

        var blocks = await db.GroupBlocks.Include(g => g.Lines)
            .Where(g => g.Status != GroupStatus.Cancelled && g.ReleasedAt == null
                        && g.ArrivalDate < to && g.DepartureDate > from)
            .ToListAsync(ct);

        return new Snapshot(
            rooms,
            stays.Where(s => typeOf.ContainsKey(s.RoomId))
                .Select(s => new StayRow(typeOf[s.RoomId], s.GroupBlockId, s.CheckIn, s.CheckOut)).ToList(),
            blocks);
    }

    private sealed record RoomRow(Guid Id, RoomType Type, RoomStatus Status);
    private sealed record StayRow(RoomType Type, Guid? GroupBlockId, DateOnly CheckIn, DateOnly CheckOut)
    {
        public bool Covers(DateOnly night) => night >= CheckIn && night < CheckOut;
    }

    private sealed class Snapshot(List<RoomRow> rooms, List<StayRow> stays, List<GroupBlock> blocks)
    {
        public int RemainingInBlock(Guid groupId, RoomType type, DateOnly night)
        {
            var block = blocks.FirstOrDefault(b => b.Id == groupId);
            if (block is null || !block.CoversNight(night)) return 0;
            var allocated = block.Lines.Where(l => l.RoomType == type).Sum(l => l.Rooms);
            var picked = stays.Count(s => s.GroupBlockId == groupId && s.Type == type && s.Covers(night));
            return Math.Max(0, allocated - picked);
        }

        public InventoryCell Cell(RoomType type, DateOnly night, Guid? exceptGroup)
        {
            var total = rooms.Count(r => r.Type == type && r.Status != RoomStatus.OutOfService);
            var sold = stays.Count(s => s.Type == type && s.Covers(night));
            var held = blocks.Where(b => b.Id != exceptGroup).Sum(b => RemainingInBlock(b.Id, type, night));
            return new InventoryCell(night, type, total, sold, held);
        }
    }
}
