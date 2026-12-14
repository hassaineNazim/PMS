using FluentValidation;

namespace Pms.Application.Features.CashRegister;

public class OpenCashSessionValidator : AbstractValidator<OpenCashSessionRequest>
{
    public OpenCashSessionValidator()
    {
        RuleFor(x => x.OpeningFloat)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Opening float cannot be negative.");
    }
}

public class CloseCashSessionValidator : AbstractValidator<CloseCashSessionRequest>
{
    public CloseCashSessionValidator()
    {
        RuleFor(x => x.CountedCash)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Counted cash cannot be negative.");
        RuleFor(x => x.Notes)
            .MaximumLength(500);
    }
}
