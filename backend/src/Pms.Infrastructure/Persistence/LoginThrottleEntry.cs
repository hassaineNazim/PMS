namespace Pms.Infrastructure.Persistence;

/// <summary>Failed-login counter (see <see cref="Security.LoginThrottle"/>). Not tenant data.</summary>
public class LoginThrottleEntry
{
    public string Key { get; set; } = string.Empty;
    public int Failures { get; set; }
    public DateTimeOffset WindowStart { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
}
