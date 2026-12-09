using Pms.Domain.Entities;
using Pms.Domain.Enums;

namespace Pms.Application.Features.Pricing;

/// <summary>A booking condition that is not met. <see cref="Code"/> is stable for the UI.</summary>
public record RuleViolation(string Code, string Message);

/// <summary>
/// Pure evaluation of the conditions of sale: rate plan stay length and advance
/// booking, and the per-date restrictions (stop sell, closed to arrival/departure,
/// min/max stay evaluated on the arrival date).
/// </summary>
public static class BookingRules
{
    public static List<RuleViolation> Check(
        RatePlan? plan, RoomType roomType, DateOnly checkIn, DateOnly checkOut, DateOnly today,
        IEnumerable<RateRestriction> restrictions)
    {
        var violations = new List<RuleViolation>();
        var nights = checkOut.DayNumber - checkIn.DayNumber;

        if (plan is not null)
        {
            if (!plan.IsActive)
                violations.Add(new("plan_inactive", $"Rate plan {plan.Code} is not active."));
            if (nights < plan.MinNights)
                violations.Add(new("min_stay", $"Rate plan {plan.Code} requires at least {plan.MinNights} night(s)."));
            if (plan.MaxNights is int maxNights && nights > maxNights)
                violations.Add(new("max_stay", $"Rate plan {plan.Code} allows at most {maxNights} night(s)."));
            if (plan.MinAdvanceDays > 0 && checkIn.DayNumber - today.DayNumber < plan.MinAdvanceDays)
                violations.Add(new("min_advance", $"Rate plan {plan.Code} must be booked {plan.MinAdvanceDays} day(s) before arrival."));
        }

        var applicable = restrictions.Where(r => r.AppliesTo(plan?.Id, roomType)).ToList();

        var closed = applicable.Where(r => r.StopSell && r.Date >= checkIn && r.Date < checkOut)
            .Select(r => r.Date).OrderBy(d => d).FirstOrDefault();
        if (closed != default)
            violations.Add(new("stop_sell", $"Sales are closed on {closed:yyyy-MM-dd}."));

        var onArrival = applicable.Where(r => r.Date == checkIn).ToList();
        if (onArrival.Any(r => r.ClosedToArrival))
            violations.Add(new("closed_to_arrival", $"Arrivals are closed on {checkIn:yyyy-MM-dd}."));
        if (onArrival.Max(r => r.MinStay) is int minStay && nights < minStay)
            violations.Add(new("min_stay", $"A minimum stay of {minStay} night(s) applies when arriving on {checkIn:yyyy-MM-dd}."));
        if (onArrival.Where(r => r.MaxStay != null).Min(r => r.MaxStay) is int maxStay && nights > maxStay)
            violations.Add(new("max_stay", $"A maximum stay of {maxStay} night(s) applies when arriving on {checkIn:yyyy-MM-dd}."));

        if (applicable.Any(r => r.Date == checkOut && r.ClosedToDeparture))
            violations.Add(new("closed_to_departure", $"Departures are closed on {checkOut:yyyy-MM-dd}."));

        return violations;
    }
}
