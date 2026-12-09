using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;

namespace Pms.Application.Features.RatePlans;

public record RatePlanDto(
    Guid Id, string Code, string Name, string? Description, RatePlanKind Kind, bool IsActive, bool IsPublic,
    decimal PriceAdjustmentPercent, decimal PriceAdjustmentAmount, MealPlan? IncludedMealPlan,
    int MinNights, int? MaxNights, int MinAdvanceDays, Guid? CompanyAccountId, bool RequiresGuarantee,
    int CancellationDeadlineHours, StayAmountRule CancellationPenalty, decimal CancellationPenaltyPercent,
    StayAmountRule NoShowPenalty, decimal NoShowPenaltyPercent, StayAmountRule DepositRule, decimal DepositPercent,
    int DepositDueDays);

public record SaveRatePlanRequest(
    string Code, string Name, string? Description, RatePlanKind Kind, bool IsActive, bool IsPublic,
    decimal PriceAdjustmentPercent, decimal PriceAdjustmentAmount, MealPlan? IncludedMealPlan,
    int MinNights, int? MaxNights, int MinAdvanceDays, Guid? CompanyAccountId, bool RequiresGuarantee,
    int CancellationDeadlineHours, StayAmountRule CancellationPenalty, decimal CancellationPenaltyPercent,
    StayAmountRule NoShowPenalty, decimal NoShowPenaltyPercent, StayAmountRule DepositRule, decimal DepositPercent,
    int DepositDueDays);

public class SaveRatePlanValidator : AbstractValidator<SaveRatePlanRequest>
{
    public SaveRatePlanValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20).Matches("^[A-Za-z0-9_-]+$")
            .WithMessage("The code may only contain letters, digits, '-' and '_'.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.PriceAdjustmentPercent).InclusiveBetween(-100, 500);
        RuleFor(x => x.MinNights).InclusiveBetween(1, 365);
        RuleFor(x => x.MaxNights).GreaterThanOrEqualTo(x => x.MinNights).When(x => x.MaxNights.HasValue);
        RuleFor(x => x.MinAdvanceDays).InclusiveBetween(0, 730);
        RuleFor(x => x.CancellationDeadlineHours).InclusiveBetween(0, 24 * 365);
        RuleFor(x => x.CancellationPenaltyPercent).InclusiveBetween(0, 100);
        RuleFor(x => x.NoShowPenaltyPercent).InclusiveBetween(0, 100);
        RuleFor(x => x.DepositPercent).InclusiveBetween(0, 100);
        RuleFor(x => x.DepositDueDays).InclusiveBetween(0, 365);
    }
}

public record RestrictionDto(Guid Id, DateOnly Date, Guid? RatePlanId, RoomType? RoomType, int? MinStay, int? MaxStay,
    bool ClosedToArrival, bool ClosedToDeparture, bool StopSell);

/// <summary>Sets (or clears) the same restriction on every matching date of a range.</summary>
/// <param name="DaysOfWeek">0 = Sunday … 6 = Saturday; null or empty = every day.</param>
public record BulkRestrictionRequest(DateOnly From, DateOnly To, int[]? DaysOfWeek, Guid? RatePlanId, RoomType? RoomType,
    int? MinStay, int? MaxStay, bool ClosedToArrival, bool ClosedToDeparture, bool StopSell, bool Clear = false);

public class BulkRestrictionValidator : AbstractValidator<BulkRestrictionRequest>
{
    public BulkRestrictionValidator()
    {
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From);
        RuleFor(x => x).Must(x => x.To.DayNumber - x.From.DayNumber <= 730).WithMessage("At most two years at once.");
        RuleFor(x => x.MinStay).InclusiveBetween(1, 365).When(x => x.MinStay.HasValue);
        RuleFor(x => x.MaxStay).InclusiveBetween(1, 365).When(x => x.MaxStay.HasValue);
    }
}

public interface IRatePlanService
{
    Task<IReadOnlyList<RatePlanDto>> GetAllAsync(CancellationToken ct = default);
    Task<RatePlanDto> CreateAsync(SaveRatePlanRequest request, CancellationToken ct = default);
    Task<RatePlanDto> UpdateAsync(Guid id, SaveRatePlanRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<RestrictionDto>> GetRestrictionsAsync(DateOnly from, DateOnly to, CancellationToken ct = default);
    Task<int> ApplyRestrictionsAsync(BulkRestrictionRequest request, CancellationToken ct = default);
}

public class RatePlanService(IApplicationDbContext db, ICurrentTenant tenant) : IRatePlanService
{
    public async Task<IReadOnlyList<RatePlanDto>> GetAllAsync(CancellationToken ct = default) =>
        (await db.RatePlans.OrderBy(p => p.Code).ToListAsync(ct)).Select(Map).ToList();

    public async Task<RatePlanDto> CreateAsync(SaveRatePlanRequest r, CancellationToken ct = default)
    {
        await ValidateAsync(r, null, ct);
        var plan = new RatePlan { TenantId = tenant.TenantId };
        Apply(plan, r);
        db.RatePlans.Add(plan);
        await db.SaveChangesAsync(ct);
        return Map(plan);
    }

    public async Task<RatePlanDto> UpdateAsync(Guid id, SaveRatePlanRequest r, CancellationToken ct = default)
    {
        var plan = await db.RatePlans.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new NotFoundException(nameof(RatePlan), id);
        await ValidateAsync(r, id, ct);
        Apply(plan, r);
        plan.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(plan);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var plan = await db.RatePlans.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new NotFoundException(nameof(RatePlan), id);
        if (await db.Reservations.AnyAsync(r => r.RatePlanId == id, ct))
            throw new BusinessRuleException("This rate plan is used by reservations: deactivate it instead.");
        db.RateRestrictions.RemoveRange(await db.RateRestrictions.Where(x => x.RatePlanId == id).ToListAsync(ct));
        db.ChannelMappings.RemoveRange(await db.ChannelMappings.Where(x => x.RatePlanId == id).ToListAsync(ct));
        db.RatePlans.Remove(plan);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<RestrictionDto>> GetRestrictionsAsync(DateOnly from, DateOnly to, CancellationToken ct = default) =>
        (await db.RateRestrictions.Where(r => r.Date >= from && r.Date <= to)
            .OrderBy(r => r.Date).ToListAsync(ct))
        .Select(r => new RestrictionDto(r.Id, r.Date, r.RatePlanId, r.RoomType, r.MinStay, r.MaxStay,
            r.ClosedToArrival, r.ClosedToDeparture, r.StopSell)).ToList();

    public async Task<int> ApplyRestrictionsAsync(BulkRestrictionRequest r, CancellationToken ct = default)
    {
        if (r.RatePlanId is Guid pid && !await db.RatePlans.AnyAsync(p => p.Id == pid, ct))
            throw new NotFoundException(nameof(RatePlan), pid);

        var existing = await db.RateRestrictions
            .Where(x => x.Date >= r.From && x.Date <= r.To && x.RatePlanId == r.RatePlanId && x.RoomType == r.RoomType)
            .ToDictionaryAsync(x => x.Date, ct);
        var days = r.DaysOfWeek is { Length: > 0 } ? r.DaysOfWeek.ToHashSet() : null;
        var empty = r.Clear || (r.MinStay is null && r.MaxStay is null && !r.ClosedToArrival && !r.ClosedToDeparture && !r.StopSell);

        var count = 0;
        for (var day = r.From; day <= r.To; day = day.AddDays(1))
        {
            if (days is not null && !days.Contains((int)day.DayOfWeek)) continue;
            existing.TryGetValue(day, out var row);
            if (empty)
            {
                if (row is not null) { db.RateRestrictions.Remove(row); count++; }
                continue;
            }
            if (row is null)
            {
                row = new RateRestriction { TenantId = tenant.TenantId, Date = day, RatePlanId = r.RatePlanId, RoomType = r.RoomType };
                db.RateRestrictions.Add(row);
            }
            row.MinStay = r.MinStay;
            row.MaxStay = r.MaxStay;
            row.ClosedToArrival = r.ClosedToArrival;
            row.ClosedToDeparture = r.ClosedToDeparture;
            row.StopSell = r.StopSell;
            count++;
        }
        await db.SaveChangesAsync(ct);
        return count;
    }

    private async Task ValidateAsync(SaveRatePlanRequest r, Guid? id, CancellationToken ct)
    {
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.RatePlans.AnyAsync(p => p.Code == code && p.Id != id, ct))
            throw new ConflictException($"A rate plan with code {code} already exists.");
        if (r.CompanyAccountId is Guid a && !await db.CompanyAccounts.AnyAsync(x => x.Id == a, ct))
            throw new NotFoundException(nameof(CompanyAccount), a);
    }

    private static void Apply(RatePlan p, SaveRatePlanRequest r)
    {
        p.Code = r.Code.Trim().ToUpperInvariant();
        p.Name = r.Name.Trim();
        p.Description = r.Description?.Trim();
        p.Kind = r.Kind;
        p.IsActive = r.IsActive;
        // A corporate rate reserved to a company is never sold publicly.
        p.IsPublic = r.IsPublic && r.CompanyAccountId is null;
        p.PriceAdjustmentPercent = r.PriceAdjustmentPercent;
        p.PriceAdjustmentAmount = r.PriceAdjustmentAmount;
        p.IncludedMealPlan = r.IncludedMealPlan;
        p.MinNights = r.MinNights;
        p.MaxNights = r.MaxNights;
        p.MinAdvanceDays = r.MinAdvanceDays;
        p.CompanyAccountId = r.CompanyAccountId;
        p.RequiresGuarantee = r.RequiresGuarantee;
        p.CancellationDeadlineHours = r.CancellationDeadlineHours;
        p.CancellationPenalty = r.CancellationPenalty;
        p.CancellationPenaltyPercent = r.CancellationPenaltyPercent;
        p.NoShowPenalty = r.NoShowPenalty;
        p.NoShowPenaltyPercent = r.NoShowPenaltyPercent;
        p.DepositRule = r.DepositRule;
        p.DepositPercent = r.DepositPercent;
        p.DepositDueDays = r.DepositDueDays;
        // Non-refundable: the full stay is due on cancellation, whatever the date.
        if (r.Kind == RatePlanKind.NonRefundable && p.CancellationPenalty == StayAmountRule.None)
            p.CancellationPenalty = StayAmountRule.FullStay;
    }

    public static RatePlanDto Map(RatePlan p) => new(
        p.Id, p.Code, p.Name, p.Description, p.Kind, p.IsActive, p.IsPublic, p.PriceAdjustmentPercent,
        p.PriceAdjustmentAmount, p.IncludedMealPlan, p.MinNights, p.MaxNights, p.MinAdvanceDays, p.CompanyAccountId,
        p.RequiresGuarantee, p.CancellationDeadlineHours, p.CancellationPenalty, p.CancellationPenaltyPercent,
        p.NoShowPenalty, p.NoShowPenaltyPercent, p.DepositRule, p.DepositPercent, p.DepositDueDays);
}
