using FluentValidation;

namespace Pms.Application.Features.Settings;

public class TenantSettingsValidator : AbstractValidator<TenantSettingsDto>
{
    public TenantSettingsValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.LegalName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.DefaultTaxRate).InclusiveBetween(0, 100).WithMessage("Default tax rate must be between 0 and 100.");
        RuleFor(x => x.FiscalStampRate).GreaterThanOrEqualTo(0);
        RuleFor(x => x.FiscalStampMinimum).GreaterThanOrEqualTo(0);
        RuleFor(x => x.BreakfastSupplement).GreaterThanOrEqualTo(0);
        RuleFor(x => x.HalfBoardSupplement).GreaterThanOrEqualTo(0);
        RuleFor(x => x.FullBoardSupplement).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ContactEmail).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.ContactEmail));
    }
}
