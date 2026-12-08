namespace Pms.Application.Common;

/// <summary>One login attempt, as seen by the brute-force protection.</summary>
/// <param name="Account">Stable identifier of the targeted account.</param>
/// <param name="TrustedDeviceId">Set when the browser already logged in to this account.</param>
/// <param name="ClientAddress">Network address of the caller.</param>
public sealed record LoginAttempt(string Account, string? TrustedDeviceId, string ClientAddress);

/// <summary>
/// Brute-force protection for the login endpoint. It blocks the source of the
/// failures rather than the account, so an attacker cannot lock a user out of the
/// devices they normally use.
/// </summary>
public interface ILoginThrottle
{
    /// <summary>Remaining wait when this attempt is blocked, null when it may proceed.</summary>
    Task<TimeSpan?> GetRetryAfterAsync(LoginAttempt attempt, CancellationToken ct = default);

    Task RegisterFailureAsync(LoginAttempt attempt, CancellationToken ct = default);

    /// <summary>Clears the failures of this source after a successful login.</summary>
    Task ResetAsync(LoginAttempt attempt, CancellationToken ct = default);
}

/// <summary>The browser behind the current login request.</summary>
public interface ILoginClient
{
    string Address { get; }

    /// <summary>Device id when this browser already logged in to the account, else null.</summary>
    string? GetTrustedDeviceId(Guid userId);

    /// <summary>Remembers this browser as a known device of the account.</summary>
    void TrustDevice(Guid userId);
}
