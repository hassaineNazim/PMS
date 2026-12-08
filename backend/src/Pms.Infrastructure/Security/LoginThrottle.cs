using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Infrastructure.Persistence;

namespace Pms.Infrastructure.Security;

/// <summary>
/// Login throttle stored in PostgreSQL, so locks survive restarts and are shared by
/// every API instance.
/// <list type="bullet">
/// <item>Known device (signed cookie): its own counter only. Nobody else can fill it,
/// so a user is never locked out of their usual browser by someone else.</item>
/// <item>Unknown device: one counter per account + address, plus a much higher one
/// per account that stops attacks spread over many addresses.</item>
/// </list>
/// </summary>
public sealed class LoginThrottle(AppDbContext db, TimeProvider clock) : ILoginThrottle
{
    public const int MaxFailuresPerSource = 5;
    public const int MaxUnknownDeviceFailuresPerAccount = 50;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    public async Task<TimeSpan?> GetRetryAfterAsync(LoginAttempt attempt, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var keys = Counters(attempt).Select(c => c.Key).ToArray();
        var lockedUntil = await db.Set<LoginThrottleEntry>().AsNoTracking()
            .Where(e => keys.Contains(e.Key) && e.LockedUntil > now)
            .MaxAsync(e => e.LockedUntil, ct);
        return lockedUntil - now;
    }

    public async Task RegisterFailureAsync(LoginAttempt attempt, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var lockedUntil = now + LockDuration;

        foreach (var (key, maxFailures) in Counters(attempt))
        {
            // Single atomic statement: parallel failures are all counted. A counter
            // restarts once its lock has been served or its window has elapsed.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO login_throttles AS t (key, failures, window_start, locked_until)
                VALUES ({key}, 1, {now}, NULL)
                ON CONFLICT (key) DO UPDATE SET
                    failures = CASE
                        WHEN COALESCE(t.locked_until, t.window_start + {Window}) <= {now} THEN 1
                        ELSE t.failures + 1 END,
                    window_start = CASE
                        WHEN COALESCE(t.locked_until, t.window_start + {Window}) <= {now} THEN {now}
                        ELSE t.window_start END,
                    locked_until = CASE
                        WHEN COALESCE(t.locked_until, t.window_start + {Window}) <= {now} THEN NULL
                        WHEN t.locked_until IS NOT NULL THEN t.locked_until
                        WHEN t.failures + 1 >= {maxFailures} THEN {lockedUntil}
                        ELSE NULL END
                """, ct);
        }

        // Keep the table small even if someone sprays random e-mails.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM login_throttles WHERE key IN (
                SELECT key FROM login_throttles
                WHERE COALESCE(locked_until, window_start + {Window}) <= {now}
                LIMIT 500 FOR UPDATE SKIP LOCKED)
            """, ct);
    }

    public async Task ResetAsync(LoginAttempt attempt, CancellationToken ct = default)
    {
        // Only this source: the account-wide counter keeps tracking an ongoing attack.
        var key = Counters(attempt)[0].Key;
        await db.Set<LoginThrottleEntry>().Where(e => e.Key == key).ExecuteDeleteAsync(ct);
    }

    /// <summary>Counters that apply to an attempt; the first one is its own source.</summary>
    private static (string Key, int MaxFailures)[] Counters(LoginAttempt a) =>
        a.TrustedDeviceId is not null
            ? [(Hash("device", a.Account, a.TrustedDeviceId), MaxFailuresPerSource)]
            :
            [
                (Hash("address", a.Account, a.ClientAddress), MaxFailuresPerSource),
                (Hash("account", a.Account, ""), MaxUnknownDeviceFailuresPerAccount)
            ];

    /// <summary>Fixed-size key that keeps e-mails and addresses out of the table.</summary>
    private static string Hash(string kind, string account, string source) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{kind}\n{account}\n{source}")));
}
