using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Features.Inventory;
using Pms.Application.Features.Pricing;
using Pms.Application.Features.Reservations;
using Pms.Application.Integrations;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;

namespace Pms.Application.Features.BookingEngine;

public record HotelInfoDto(string Name, string? City, string? Country, string? Phone, string? Email, string Currency,
    TimeOnly CheckInTime, TimeOnly CheckOutTime, DateOnly Today);

public record OfferDto(Guid RatePlanId, string RatePlanCode, string RatePlanName, string? Description, RatePlanKind Kind,
    MealPlan? IncludedMealPlan, decimal Total, decimal AveragePerNight, bool NonRefundable,
    int CancellationDeadlineHours, StayAmountRule DepositRule, decimal DepositPercent);

public record RoomTypeOfferDto(RoomType RoomType, int Capacity, int Available, IReadOnlyList<OfferDto> Offers);

public record PublicSearchResultDto(DateOnly CheckIn, DateOnly CheckOut, int Nights, string Currency,
    IReadOnlyList<RoomTypeOfferDto> RoomTypes);

public record PublicBookingRequest(DateOnly CheckIn, DateOnly CheckOut, RoomType RoomType, Guid RatePlanId,
    int Adults, int Children, string FirstName, string LastName, string Email, string? Phone, string? Nationality,
    string? Language, string? Notes, bool AcceptConditions);

public class PublicBookingValidator : AbstractValidator<PublicBookingRequest>
{
    public PublicBookingValidator()
    {
        RuleFor(x => x.CheckOut).GreaterThan(x => x.CheckIn);
        RuleFor(x => x).Must(x => x.CheckOut.DayNumber - x.CheckIn.DayNumber <= 30).WithMessage("At most 30 nights online.");
        RuleFor(x => x.Adults).InclusiveBetween(1, 10);
        RuleFor(x => x.Children).InclusiveBetween(0, 10);
        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.LastName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(255);
        RuleFor(x => x.Phone).MaximumLength(30);
        RuleFor(x => x.Nationality).MaximumLength(60);
        RuleFor(x => x.Language).Must(l => l is null or "fr" or "en" or "ar").WithMessage("Language must be fr, en or ar.");
        RuleFor(x => x.Notes).MaximumLength(1000)
            .Must(n => !HotelData.LooksLikeCardNumber(n)).WithMessage(GuaranteeRules.NoCardNumber);
        RuleFor(x => x.AcceptConditions).Equal(true).WithMessage("The booking conditions must be accepted.");
    }
}

public record PublicBookingConfirmationDto(string ConfirmationCode, string GuestName, DateOnly CheckIn, DateOnly CheckOut,
    RoomType RoomType, string RatePlanName, decimal Total, decimal DepositRequired, DateOnly? DepositDueDate,
    string Currency, bool NonRefundable, DateTime? FreeCancellationUntil);

/// <summary>
/// Public booking engine of an establishment, addressed by its slug. Anonymous:
/// every call opens a tenant scope from the slug and only sells public rate plans.
/// </summary>
public interface IBookingEngineService
{
    Task<HotelInfoDto> GetHotelAsync(string slug, CancellationToken ct = default);
    Task<PublicSearchResultDto> SearchAsync(string slug, DateOnly checkIn, DateOnly checkOut, int adults, int children, CancellationToken ct = default);
    Task<PublicBookingConfirmationDto> BookAsync(string slug, PublicBookingRequest request, CancellationToken ct = default);
}

public class BookingEngineService(
    IApplicationDbContext db,
    ICurrentTenant tenant,
    IInventoryService inventory,
    IPricingService pricing,
    IReservationService reservations,
    INotificationProvider notifications) : IBookingEngineService
{
    public async Task<HotelInfoDto> GetHotelAsync(string slug, CancellationToken ct = default)
    {
        var t = await ResolveAsync(slug, ct);
        return new HotelInfoDto(t.Name, t.City, t.Country, t.Phone, t.ContactEmail, t.Currency, t.CheckInTime,
            t.CheckOutTime, t.BusinessDate);
    }

    public async Task<PublicSearchResultDto> SearchAsync(string slug, DateOnly checkIn, DateOnly checkOut, int adults,
        int children, CancellationToken ct = default)
    {
        var t = await ResolveAsync(slug, ct);
        if (checkOut <= checkIn) throw new BusinessRuleException("Check-out must be after check-in.");
        if (checkIn < t.BusinessDate) throw new BusinessRuleException("The arrival date is in the past.");
        if (checkOut.DayNumber - checkIn.DayNumber > 30) throw new BusinessRuleException("At most 30 nights online.");

        using var _ = tenant.BeginScope(t.Id);
        var nights = checkOut.DayNumber - checkIn.DayNumber;
        var guests = Math.Max(1, adults + children);

        var cells = await inventory.GetAsync(checkIn, checkOut, ct);
        var plans = await db.RatePlans.Where(p => p.IsActive && p.IsPublic && p.CompanyAccountId == null)
            .OrderBy(p => p.Code).ToListAsync(ct);
        var restrictions = await db.RateRestrictions.Where(r => r.Date >= checkIn && r.Date <= checkOut).ToListAsync(ct);
        var rooms = await db.Rooms.Where(r => r.Status != RoomStatus.OutOfService).ToListAsync(ct);

        var result = new List<RoomTypeOfferDto>();
        foreach (var type in rooms.Select(r => r.Type).Distinct().OrderBy(x => x))
        {
            var typeRooms = rooms.Where(r => r.Type == type).ToList();
            var capacity = typeRooms.Max(r => r.Capacity);
            if (capacity < guests) continue;
            var available = cells.Where(c => c.RoomType == type).Select(c => c.Available).DefaultIfEmpty(0).Min();
            if (available <= 0) continue;

            // The cheapest room of the type sets the public price.
            var reference = typeRooms.OrderBy(r => r.PricePerNight).First();
            var offers = new List<OfferDto>();
            foreach (var plan in plans)
            {
                if (BookingRules.Check(plan, type, checkIn, checkOut, t.BusinessDate, restrictions).Count > 0) continue;
                var rates = await pricing.GetNightlyRatesAsync(type, reference.PricePerNight, checkIn, checkOut, plan, ct);
                var room = rates.Sum();
                var total = decimal.Round(room, 2); // an included board is priced into the plan
                offers.Add(new OfferDto(plan.Id, plan.Code, plan.Name, plan.Description, plan.Kind, plan.IncludedMealPlan,
                    total, decimal.Round(total / nights, 2), plan.Kind == RatePlanKind.NonRefundable,
                    plan.CancellationDeadlineHours, plan.DepositRule, plan.DepositPercent));
            }
            if (offers.Count > 0)
                result.Add(new RoomTypeOfferDto(type, capacity, available, offers.OrderBy(o => o.Total).ToList()));
        }
        return new PublicSearchResultDto(checkIn, checkOut, nights, t.Currency, result);
    }

    public async Task<PublicBookingConfirmationDto> BookAsync(string slug, PublicBookingRequest r, CancellationToken ct = default)
    {
        var t = await ResolveAsync(slug, ct);
        if (r.CheckIn < t.BusinessDate) throw new BusinessRuleException("The arrival date is in the past.");

        using var _ = tenant.BeginScope(t.Id);
        var plan = await db.RatePlans.FirstOrDefaultAsync(p => p.Id == r.RatePlanId && p.IsActive && p.IsPublic && p.CompanyAccountId == null, ct)
            ?? throw new BusinessRuleException("This offer is no longer available.");

        var room = await inventory.FindFreeRoomAsync(r.RoomType, r.CheckIn, r.CheckOut, ct)
            ?? throw new ConflictException("No room of this type is left for these dates.");
        if (room.Capacity < r.Adults + r.Children)
            throw new BusinessRuleException("Too many guests for this room type.");

        var email = r.Email.Trim().ToLowerInvariant();
        var guest = await db.Guests.FirstOrDefaultAsync(g => g.Email == email
            && g.LastName.ToLower() == r.LastName.Trim().ToLower(), ct);
        if (guest is null)
        {
            guest = new Guest
            {
                TenantId = t.Id,
                FirstName = r.FirstName.Trim(),
                LastName = r.LastName.Trim(),
                Email = email,
                Phone = r.Phone?.Trim(),
                Nationality = r.Nationality?.Trim(),
                Language = r.Language ?? "fr"
            };
            db.Guests.Add(guest);
            await db.SaveChangesAsync(ct);
        }

        var reservation = await reservations.CreateFromDraftAsync(new ReservationDraft(
            guest.Id, room.Id, r.CheckIn, r.CheckOut, r.Adults, r.Children,
            plan.IncludedMealPlan ?? MealPlan.RoomOnly, r.Notes?.Trim(), "Web", plan.Id,
            // Online bookings are guaranteed by the deposit the plan asks for, if any.
            GuaranteeType: plan.DepositRule != StayAmountRule.None ? GuaranteeType.Deposit : GuaranteeType.None,
            EnforceConditions: true), ct);

        DateTime? freeUntil = reservation.NonRefundable || reservation.CancellationPenalty == StayAmountRule.None
            ? null
            : reservation.CheckIn.ToDateTime(t.CheckInTime).AddHours(-reservation.CancellationDeadlineHours);
        var confirmation = new PublicBookingConfirmationDto(reservation.ConfirmationCode ?? "", guest.FullName,
            reservation.CheckIn, reservation.CheckOut, r.RoomType, plan.Name, reservation.TotalAmount + reservation.MealPlanTotal,
            reservation.DepositRequired, reservation.DepositDueDate, t.Currency, reservation.NonRefundable, freeUntil);

        db.Audit(t.Id, "booking_engine_reservation", nameof(Reservation), reservation.Id,
            new { reservation.ConfirmationCode, plan = plan.Code, roomType = r.RoomType.ToString() });
        await db.SaveChangesAsync(ct);

        try
        {
            await notifications.SendAsync(email, $"{t.Name} — confirmation {confirmation.ConfirmationCode}",
                ConfirmationText(confirmation, t, guest.Language), ct);
        }
        catch (Exception)
        {
            // Best effort: the booking stands even if the e-mail fails.
        }
        return confirmation;
    }

    private async Task<Tenant> ResolveAsync(string slug, CancellationToken ct)
    {
        var key = (slug ?? "").Trim().ToLowerInvariant();
        var t = await db.Tenants.IgnoreQueryFilters().Include(x => x.License)
            .FirstOrDefaultAsync(x => x.Slug == key, ct);
        if (t is null || !t.IsActive || !t.BookingEngineEnabled || t.License is null || !t.License.IsValid(DateTimeOffset.UtcNow))
            throw new NotFoundException("Hotel", key);
        return t;
    }

    private static string ConfirmationText(PublicBookingConfirmationDto c, Tenant t, string language) => language switch
    {
        "en" => $"Dear {c.GuestName},\n\nYour booking {c.ConfirmationCode} at {t.Name} is confirmed: " +
                $"{c.CheckIn:dd/MM/yyyy} to {c.CheckOut:dd/MM/yyyy}, {c.RatePlanName}, total {c.Total:N2} {c.Currency}." +
                (c.DepositRequired > 0 ? $"\nDeposit of {c.DepositRequired:N2} {c.Currency} due by {c.DepositDueDate:dd/MM/yyyy}." : "") +
                $"\n\nSee you soon,\n{t.Name}",
        "ar" => $"السيد(ة) {c.GuestName}،\n\nتم تأكيد حجزكم رقم {c.ConfirmationCode} في {t.Name}: " +
                $"من {c.CheckIn:dd/MM/yyyy} إلى {c.CheckOut:dd/MM/yyyy}، {c.RatePlanName}، المجموع {c.Total:N2} {c.Currency}." +
                (c.DepositRequired > 0 ? $"\nعربون {c.DepositRequired:N2} {c.Currency} قبل {c.DepositDueDate:dd/MM/yyyy}." : "") +
                $"\n\nإلى اللقاء،\n{t.Name}",
        _ => $"Madame, Monsieur {c.GuestName},\n\nVotre réservation {c.ConfirmationCode} à {t.Name} est confirmée : " +
             $"du {c.CheckIn:dd/MM/yyyy} au {c.CheckOut:dd/MM/yyyy}, {c.RatePlanName}, total {c.Total:N2} {c.Currency}." +
             (c.DepositRequired > 0 ? $"\nArrhes de {c.DepositRequired:N2} {c.Currency} à régler avant le {c.DepositDueDate:dd/MM/yyyy}." : "") +
             $"\n\nÀ bientôt,\n{t.Name}"
    };
}
