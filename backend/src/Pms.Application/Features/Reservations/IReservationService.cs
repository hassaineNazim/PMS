using Pms.Domain.Entities;

namespace Pms.Application.Features.Reservations;

public interface IReservationService
{
    Task<IReadOnlyList<ReservationDto>> GetAllAsync(DateOnly? from, DateOnly? to, CancellationToken ct = default);
    Task<ReservationDto> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AvailableRoomDto>> GetAvailableRoomsAsync(AvailabilityRequest request, CancellationToken ct = default);
    Task<ReservationDto> CreateAsync(CreateReservationRequest request, CancellationToken ct = default);

    /// <summary>Creates a reservation from any source (group rooming list, booking engine, channel).</summary>
    Task<Reservation> CreateFromDraftAsync(ReservationDraft draft, CancellationToken ct = default);

    Task<ReservationDto> UpdateAsync(Guid id, UpdateReservationRequest request, CancellationToken ct = default);
    Task<CancellationQuoteDto> GetCancellationQuoteAsync(Guid id, CancellationToken ct = default);
    Task<ReservationDto> CancelAsync(Guid id, CancelReservationRequest? request = null, CancellationToken ct = default);

    /// <summary>Marks an arrival that did not come; charges the no-show fee when the booking was guaranteed.</summary>
    Task<ReservationDto> MarkNoShowAsync(Guid id, NoShowRequest? request = null, CancellationToken ct = default);

    /// <summary>No-show without permission checks, used by the night audit.</summary>
    Task MarkNoShowBySystemAsync(Guid id, CancellationToken ct = default);
}
