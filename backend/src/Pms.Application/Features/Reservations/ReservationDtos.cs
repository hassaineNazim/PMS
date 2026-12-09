using Pms.Domain.Enums;

namespace Pms.Application.Features.Reservations;

public record ReservationDto(
    Guid Id,
    Guid GuestId,
    string GuestName,
    Guid RoomId,
    string RoomNumber,
    RoomType RoomType,
    DateOnly CheckIn,
    DateOnly CheckOut,
    int Nights,
    ReservationStatus Status,
    int Adults,
    int Children,
    MealPlan MealPlan,
    decimal MealPlanTotal,
    decimal RoomTotal,
    decimal TotalAmount,
    string? Notes,
    string? AccompanyingGuests,
    string? ConfirmationCode = null,
    string? Source = null,
    Guid? RatePlanId = null,
    string? RatePlanName = null,
    decimal? NegotiatedRate = null,
    Guid? CompanyAccountId = null,
    string? CompanyAccountName = null,
    Guid? AgencyAccountId = null,
    string? AgencyAccountName = null,
    Guid? GroupBlockId = null,
    string? GroupName = null,
    string? ChannelName = null,
    string? ExternalReference = null,
    GuaranteeType GuaranteeType = GuaranteeType.None,
    string? GuaranteeReference = null,
    decimal DepositRequired = 0,
    decimal DepositPaid = 0,
    DateOnly? DepositDueDate = null,
    bool NonRefundable = false,
    int CancellationDeadlineHours = 0,
    StayAmountRule CancellationPenalty = StayAmountRule.None,
    StayAmountRule NoShowPenalty = StayAmountRule.None,
    decimal CancellationFee = 0,
    string? CancellationReason = null,
    DateTimeOffset? CancelledAt = null);

public record CreateReservationRequest(
    Guid GuestId,
    Guid RoomId,
    DateOnly CheckIn,
    DateOnly CheckOut,
    int Adults,
    int Children,
    MealPlan MealPlan,
    string? Notes,
    string? Source,
    Guid? RatePlanId = null,
    Guid? CompanyAccountId = null,
    Guid? AgencyAccountId = null,
    GuaranteeType GuaranteeType = GuaranteeType.None,
    string? GuaranteeReference = null,
    Guid? GroupBlockId = null,
    bool OverrideRestrictions = false);

public record UpdateReservationRequest(
    Guid GuestId,
    Guid RoomId,
    DateOnly CheckIn,
    DateOnly CheckOut,
    int Adults,
    int Children,
    MealPlan MealPlan,
    string? Notes,
    Guid? RatePlanId = null,
    Guid? CompanyAccountId = null,
    Guid? AgencyAccountId = null,
    GuaranteeType GuaranteeType = GuaranteeType.None,
    string? GuaranteeReference = null,
    bool OverrideRestrictions = false);

public record CancelReservationRequest(string? Reason, bool WaiveFee = false);
public record NoShowRequest(bool WaiveFee = false);

/// <summary>What cancelling now would cost.</summary>
public record CancellationQuoteDto(
    decimal Fee,
    bool NonRefundable,
    bool WithinFreePeriod,
    DateTime? FreeCancellationUntil,
    StayAmountRule Rule,
    decimal DepositPaid,
    string Currency);

/// <summary>Query for free rooms over a date range (used by the booking screen).</summary>
public record AvailabilityRequest(DateOnly CheckIn, DateOnly CheckOut, RoomType? Type,
    Guid? RatePlanId = null, Guid? GroupBlockId = null);

public record AvailableRoomDto(
    Guid RoomId,
    string Number,
    RoomType Type,
    int Capacity,
    decimal PricePerNight,
    int Nights,
    decimal EstimatedTotal,
    IReadOnlyList<string>? Restrictions = null);

/// <summary>Everything needed to create a reservation, from any source (desk, group, web, channel).</summary>
public record ReservationDraft(
    Guid GuestId,
    Guid RoomId,
    DateOnly CheckIn,
    DateOnly CheckOut,
    int Adults,
    int Children,
    MealPlan MealPlan,
    string? Notes,
    string? Source,
    Guid? RatePlanId = null,
    Guid? CompanyAccountId = null,
    Guid? AgencyAccountId = null,
    GuaranteeType GuaranteeType = GuaranteeType.None,
    string? GuaranteeReference = null,
    Guid? GroupBlockId = null,
    decimal? NegotiatedRate = null,
    Guid? ChannelId = null,
    string? ExternalReference = null,
    bool EnforceConditions = true,
    bool OverrideRestrictions = false);
