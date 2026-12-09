using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Features.Inventory;
using Pms.Application.Features.Reservations;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;

namespace Pms.Application.Features.Groups;

public record GroupLineDto(Guid Id, RoomType RoomType, int Rooms, decimal RatePerNight, int PickedUp);

public record GroupDto(
    Guid Id, string Code, string Name, Guid? CompanyAccountId, string? CompanyAccountName,
    string? ContactName, string? ContactEmail, string? ContactPhone,
    DateOnly ArrivalDate, DateOnly DepartureDate, DateOnly CutoffDate, GroupStatus Status, MealPlan MealPlan,
    bool RoomsBilledToAccount, string? Notes, DateTimeOffset? ReleasedAt,
    IReadOnlyList<GroupLineDto> Lines, int RoomsBlocked, int RoomsPickedUp, decimal ExpectedRoomRevenue);

public record GroupLineRequest(RoomType RoomType, int Rooms, decimal RatePerNight);

public record SaveGroupRequest(
    string Code, string Name, Guid? CompanyAccountId, string? ContactName, string? ContactEmail, string? ContactPhone,
    DateOnly ArrivalDate, DateOnly DepartureDate, DateOnly CutoffDate, GroupStatus Status, MealPlan MealPlan,
    bool RoomsBilledToAccount, string? Notes, IReadOnlyList<GroupLineRequest> Lines);

public class SaveGroupValidator : AbstractValidator<SaveGroupRequest>
{
    public SaveGroupValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20).Matches("^[A-Za-z0-9_-]+$")
            .WithMessage("The code may only contain letters, digits, '-' and '_'.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.DepartureDate).GreaterThan(x => x.ArrivalDate);
        RuleFor(x => x.CutoffDate).LessThanOrEqualTo(x => x.ArrivalDate)
            .WithMessage("The cut-off date must be on or before the arrival date.");
        RuleFor(x => x.ContactEmail).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.ContactEmail));
        RuleFor(x => x.Lines).NotNull();
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.Rooms).InclusiveBetween(1, 500);
            l.RuleFor(x => x.RatePerNight).GreaterThanOrEqualTo(0);
        });
        RuleFor(x => x.Lines).Must(l => l.Select(x => x.RoomType).Distinct().Count() == l.Count)
            .WithMessage("One line per room type.");
    }
}

public record RoomingEntry(string FirstName, string LastName, RoomType RoomType, int Adults, int Children,
    string? Email, string? Phone, string? Nationality);

public record RoomingResultDto(IReadOnlyList<RoomingLineResult> Lines);
public record RoomingLineResult(string GuestName, bool Success, Guid? ReservationId, string? RoomNumber, string? Error);

public interface IGroupService
{
    Task<IReadOnlyList<GroupDto>> GetAllAsync(CancellationToken ct = default);
    Task<GroupDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<GroupDto> CreateAsync(SaveGroupRequest request, CancellationToken ct = default);
    Task<GroupDto> UpdateAsync(Guid id, SaveGroupRequest request, CancellationToken ct = default);

    /// <summary>Creates the guests and reservations of a rooming list on the block.</summary>
    Task<RoomingResultDto> AddRoomingListAsync(Guid id, IReadOnlyList<RoomingEntry> entries, CancellationToken ct = default);

    /// <summary>Returns the unpicked rooms to general sale now.</summary>
    Task<GroupDto> ReleaseAsync(Guid id, CancellationToken ct = default);

    /// <summary>Cancels the group and its expected arrivals (no fees).</summary>
    Task<GroupDto> CancelAsync(Guid id, CancellationToken ct = default);
}

public class GroupService(
    IApplicationDbContext db,
    ICurrentTenant tenant,
    IReservationService reservations,
    IInventoryService inventory) : IGroupService
{
    public async Task<IReadOnlyList<GroupDto>> GetAllAsync(CancellationToken ct = default)
    {
        var groups = await db.GroupBlocks.Include(g => g.Lines).Include(g => g.CompanyAccount)
            .OrderByDescending(g => g.ArrivalDate).ToListAsync(ct);
        var pickups = await PickupsAsync(groups.Select(g => g.Id).ToList(), ct);
        return groups.Select(g => Map(g, pickups)).ToList();
    }

    public async Task<GroupDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var g = await LoadAsync(id, ct);
        return Map(g, await PickupsAsync([id], ct));
    }

    public async Task<GroupDto> CreateAsync(SaveGroupRequest r, CancellationToken ct = default)
    {
        await ValidateAsync(r, null, ct);
        var group = new GroupBlock { TenantId = tenant.TenantId };
        await db.ExecuteInTransactionAsync(async token =>
        {
            await db.LockAsync($"inventory:{tenant.TenantId}", token);
            Apply(group, r);
            db.GroupBlocks.Add(group);
            await EnsureBlockFitsAsync(group, null, token);
            await db.SaveChangesAsync(token);
        }, ct);
        return await GetAsync(group.Id, ct);
    }

    public async Task<GroupDto> UpdateAsync(Guid id, SaveGroupRequest r, CancellationToken ct = default)
    {
        var group = await LoadAsync(id, ct);
        if (group.Status == GroupStatus.Cancelled) throw new BusinessRuleException("This group is cancelled.");
        await ValidateAsync(r, id, ct);

        var pickups = await PickupsAsync([id], ct);
        foreach (var line in r.Lines)
        {
            var picked = pickups.Where(p => p.Key.Group == id && p.Key.Type == line.RoomType).Sum(p => p.Value);
            if (line.Rooms < picked)
                throw new BusinessRuleException($"{picked} {line.RoomType} room(s) are already picked up: the block cannot be smaller.");
        }

        await db.ExecuteInTransactionAsync(async token =>
        {
            await db.LockAsync($"inventory:{tenant.TenantId}", token);
            db.GroupBlockLines.RemoveRange(group.Lines);
            group.Lines.Clear();
            Apply(group, r);
            group.UpdatedAt = DateTimeOffset.UtcNow;
            await EnsureBlockFitsAsync(group, id, token);
            await db.SaveChangesAsync(token);
        }, ct);
        return await GetAsync(id, ct);
    }

    public async Task<RoomingResultDto> AddRoomingListAsync(Guid id, IReadOnlyList<RoomingEntry> entries, CancellationToken ct = default)
    {
        var group = await LoadAsync(id, ct);
        if (group.Status == GroupStatus.Cancelled) throw new BusinessRuleException("This group is cancelled.");
        if (entries.Count == 0) throw new BusinessRuleException("The rooming list is empty.");
        if (entries.Count > 300) throw new BusinessRuleException("At most 300 names at once.");

        var results = new List<RoomingLineResult>();
        foreach (var e in entries)
        {
            var name = $"{e.FirstName} {e.LastName}".Trim();
            try
            {
                if (string.IsNullOrWhiteSpace(e.FirstName) || string.IsNullOrWhiteSpace(e.LastName))
                    throw new BusinessRuleException("First and last name are required.");
                var line = group.Lines.FirstOrDefault(l => l.RoomType == e.RoomType);
                var room = await inventory.FindFreeRoomAsync(e.RoomType, group.ArrivalDate, group.DepartureDate, ct)
                    ?? throw new ConflictException($"No free {e.RoomType} room for the group dates.");

                var guest = new Guest
                {
                    TenantId = tenant.TenantId,
                    FirstName = e.FirstName.Trim(),
                    LastName = e.LastName.Trim(),
                    Email = e.Email?.Trim(),
                    Phone = e.Phone?.Trim(),
                    Nationality = e.Nationality?.Trim()
                };
                db.Guests.Add(guest);
                await db.SaveChangesAsync(ct);

                var res = await reservations.CreateFromDraftAsync(new ReservationDraft(
                    guest.Id, room.Id, group.ArrivalDate, group.DepartureDate, Math.Max(1, e.Adults), Math.Max(0, e.Children),
                    group.MealPlan, $"Groupe {group.Code}", "Group",
                    CompanyAccountId: group.CompanyAccountId,
                    GuaranteeType: group.CompanyAccountId != null ? GuaranteeType.CompanyAccount : GuaranteeType.None,
                    GroupBlockId: group.Id,
                    NegotiatedRate: line?.RatePerNight,
                    EnforceConditions: false), ct);
                results.Add(new RoomingLineResult(name, true, res.Id, room.Number, null));
            }
            catch (DomainException ex)
            {
                results.Add(new RoomingLineResult(name, false, null, null, ex.Message));
            }
        }
        db.Audit(tenant.TenantId, "group_rooming_list", nameof(GroupBlock), id,
            new { added = results.Count(r => r.Success), failed = results.Count(r => !r.Success) });
        await db.SaveChangesAsync(ct);
        return new RoomingResultDto(results);
    }

    public async Task<GroupDto> ReleaseAsync(Guid id, CancellationToken ct = default)
    {
        var group = await LoadAsync(id, ct);
        if (group.ReleasedAt != null) throw new BusinessRuleException("The block is already released.");
        group.ReleasedAt = DateTimeOffset.UtcNow;
        db.Audit(tenant.TenantId, "group_released", nameof(GroupBlock), id, new { group.Code });
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<GroupDto> CancelAsync(Guid id, CancellationToken ct = default)
    {
        var group = await LoadAsync(id, ct);
        if (group.Status == GroupStatus.Cancelled) throw new BusinessRuleException("This group is already cancelled.");
        if (await db.Reservations.AnyAsync(r => r.GroupBlockId == id && r.Status == ReservationStatus.CheckedIn, ct))
            throw new BusinessRuleException("Guests of this group are in house: check them out first.");

        var expected = await db.Reservations
            .Where(r => r.GroupBlockId == id && r.Status == ReservationStatus.Confirmed)
            .Select(r => r.Id).ToListAsync(ct);
        foreach (var rid in expected)
            await reservations.CancelAsync(rid, new CancelReservationRequest($"Annulation du groupe {group.Code}", WaiveFee: true), ct);

        group.Status = GroupStatus.Cancelled;
        db.Audit(tenant.TenantId, "group_cancelled", nameof(GroupBlock), id, new { group.Code, reservations = expected.Count });
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>The unpicked part of the block must still be sellable when it is created or grown.</summary>
    private async Task EnsureBlockFitsAsync(GroupBlock group, Guid? existingId, CancellationToken ct)
    {
        var cells = await inventory.GetAsync(group.ArrivalDate, group.DepartureDate, ct);
        var pickups = existingId is Guid id ? await PickupsAsync([id], ct) : [];
        foreach (var line in group.Lines)
        {
            for (var night = group.ArrivalDate; night < group.DepartureDate; night = night.AddDays(1))
            {
                var cell = cells.First(c => c.RoomType == line.RoomType && c.Date == night);
                // The cell counts the current version of this block as held: remove it first.
                var currentHold = 0;
                if (existingId is Guid gid)
                {
                    var picked = pickups.Where(p => p.Key.Group == gid && p.Key.Type == line.RoomType && p.Key.Night == night)
                        .Sum(p => p.Value);
                    var previous = await db.GroupBlockLines.AsNoTracking()
                        .Where(l => l.GroupBlockId == gid && l.RoomType == line.RoomType).SumAsync(l => l.Rooms, ct);
                    currentHold = Math.Max(0, previous - picked);
                    var pickedNow = picked;
                    var needed = Math.Max(0, line.Rooms - pickedNow);
                    if (cell.Available + currentHold < needed)
                        throw new ConflictException($"Only {cell.Available + currentHold} {line.RoomType} room(s) can be held on {night:yyyy-MM-dd}.");
                }
                else if (cell.Available < line.Rooms)
                {
                    throw new ConflictException($"Only {cell.Available} {line.RoomType} room(s) can be held on {night:yyyy-MM-dd}.");
                }
            }
        }
    }

    private async Task ValidateAsync(SaveGroupRequest r, Guid? id, CancellationToken ct)
    {
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.GroupBlocks.AnyAsync(g => g.Code == code && g.Id != id, ct))
            throw new ConflictException($"A group with code {code} already exists.");
        if (r.CompanyAccountId is Guid a && !await db.CompanyAccounts.AnyAsync(x => x.Id == a && x.IsActive, ct))
            throw new BusinessRuleException("Unknown or inactive company account.");
        if (r.RoomsBilledToAccount && r.CompanyAccountId is null)
            throw new BusinessRuleException("Choose the company account that pays the rooms.");
        if (r.DepartureDate.DayNumber - r.ArrivalDate.DayNumber > 60)
            throw new BusinessRuleException("A block covers at most 60 nights.");
    }

    private void Apply(GroupBlock g, SaveGroupRequest r)
    {
        g.Code = r.Code.Trim().ToUpperInvariant();
        g.Name = r.Name.Trim();
        g.CompanyAccountId = r.CompanyAccountId;
        g.ContactName = r.ContactName?.Trim();
        g.ContactEmail = r.ContactEmail?.Trim();
        g.ContactPhone = r.ContactPhone?.Trim();
        g.ArrivalDate = r.ArrivalDate;
        g.DepartureDate = r.DepartureDate;
        g.CutoffDate = r.CutoffDate;
        g.Status = r.Status == GroupStatus.Cancelled ? g.Status : r.Status;
        g.MealPlan = r.MealPlan;
        g.RoomsBilledToAccount = r.RoomsBilledToAccount;
        g.Notes = r.Notes?.Trim();
        foreach (var l in r.Lines)
            g.Lines.Add(new GroupBlockLine
            {
                TenantId = tenant.TenantId, GroupBlockId = g.Id, RoomType = l.RoomType, Rooms = l.Rooms, RatePerNight = l.RatePerNight
            });
    }

    private async Task<GroupBlock> LoadAsync(Guid id, CancellationToken ct) =>
        await db.GroupBlocks.Include(g => g.Lines).Include(g => g.CompanyAccount).FirstOrDefaultAsync(g => g.Id == id, ct)
        ?? throw new NotFoundException(nameof(GroupBlock), id);

    /// <summary>Reservations picked up per (group, room type, night).</summary>
    private async Task<Dictionary<(Guid Group, RoomType Type, DateOnly Night), int>> PickupsAsync(List<Guid> ids, CancellationToken ct)
    {
        var stays = await db.Reservations.Include(r => r.Room)
            .Where(r => r.GroupBlockId != null && ids.Contains(r.GroupBlockId.Value)
                        && (r.Status == ReservationStatus.Confirmed || r.Status == ReservationStatus.CheckedIn || r.Status == ReservationStatus.CheckedOut))
            .Select(r => new { Group = r.GroupBlockId!.Value, r.Room!.Type, r.CheckIn, r.CheckOut })
            .ToListAsync(ct);
        var result = new Dictionary<(Guid, RoomType, DateOnly), int>();
        foreach (var s in stays)
            for (var night = s.CheckIn; night < s.CheckOut; night = night.AddDays(1))
            {
                var key = (s.Group, s.Type, night);
                result[key] = result.GetValueOrDefault(key) + 1;
            }
        return result;
    }

    private static GroupDto Map(GroupBlock g, Dictionary<(Guid Group, RoomType Type, DateOnly Night), int> pickups)
    {
        int Picked(RoomType type) => pickups.Where(p => p.Key.Group == g.Id && p.Key.Type == type && p.Key.Night == g.ArrivalDate)
            .Sum(p => p.Value);
        var lines = g.Lines.OrderBy(l => l.RoomType)
            .Select(l => new GroupLineDto(l.Id, l.RoomType, l.Rooms, l.RatePerNight, Picked(l.RoomType))).ToList();
        var nights = Math.Max(1, g.DepartureDate.DayNumber - g.ArrivalDate.DayNumber);
        return new GroupDto(g.Id, g.Code, g.Name, g.CompanyAccountId, g.CompanyAccount?.Name, g.ContactName,
            g.ContactEmail, g.ContactPhone, g.ArrivalDate, g.DepartureDate, g.CutoffDate, g.Status, g.MealPlan,
            g.RoomsBilledToAccount, g.Notes, g.ReleasedAt, lines, lines.Sum(l => l.Rooms), lines.Sum(l => l.PickedUp),
            decimal.Round(lines.Sum(l => l.Rooms * l.RatePerNight * nights), 2));
    }
}
