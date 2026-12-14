using FluentValidation;

namespace Pms.Application.Features.CheckIn;

public class CheckInRequestValidator : AbstractValidator<CheckInRequest>
{
    public CheckInRequestValidator()
    {
        RuleFor(x => x.AccompanyingGuests)
            .MaximumLength(2000)
            .WithMessage("Accompanying guests text cannot exceed 2000 characters.");
    }
}
