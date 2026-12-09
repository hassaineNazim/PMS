using FluentValidation;
using Pms.Application.Common;

namespace Pms.Application.Features.Reservations;

internal static class GuaranteeRules
{
    public const string NoCardNumber =
        "Never store a full card number: keep only a reference such as \"Visa ****1234 exp. 08/28\".";
}

public class CreateReservationValidator : AbstractValidator<CreateReservationRequest>
{
    public CreateReservationValidator()
    {
        RuleFor(x => x.GuestId).NotEmpty();
        RuleFor(x => x.RoomId).NotEmpty();
        RuleFor(x => x.CheckOut).GreaterThan(x => x.CheckIn)
            .WithMessage("Check-out must be after check-in.");
        RuleFor(x => x.Adults).GreaterThanOrEqualTo(1);
        RuleFor(x => x.Children).GreaterThanOrEqualTo(0);
        RuleFor(x => x.GuaranteeReference).MaximumLength(120)
            .Must(r => !HotelData.LooksLikeCardNumber(r)).WithMessage(GuaranteeRules.NoCardNumber);
    }
}

public class UpdateReservationValidator : AbstractValidator<UpdateReservationRequest>
{
    public UpdateReservationValidator()
    {
        RuleFor(x => x.GuestId).NotEmpty();
        RuleFor(x => x.RoomId).NotEmpty();
        RuleFor(x => x.CheckOut).GreaterThan(x => x.CheckIn)
            .WithMessage("Check-out must be after check-in.");
        RuleFor(x => x.Adults).GreaterThanOrEqualTo(1);
        RuleFor(x => x.GuaranteeReference).MaximumLength(120)
            .Must(r => !HotelData.LooksLikeCardNumber(r)).WithMessage(GuaranteeRules.NoCardNumber);
    }
}

public class AvailabilityValidator : AbstractValidator<AvailabilityRequest>
{
    public AvailabilityValidator()
    {
        RuleFor(x => x.CheckOut).GreaterThan(x => x.CheckIn)
            .WithMessage("Check-out must be after check-in.");
    }
}
