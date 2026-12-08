namespace Pms.Application.Common;

/// <summary>
/// Per-account brute-force protection for the login endpoint: after too many
/// failures an account is locked for a while, whichever IP the attempts come from.
/// </summary>
public interface ILoginThrottle
{
    /// <summary>True when <paramref name="key"/> is currently locked.</summary>
    bool IsLocked(string key, out TimeSpan retryAfter);

    void RegisterFailure(string key);

    void Reset(string key);
}
