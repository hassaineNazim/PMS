using System.Collections.Concurrent;
using Pms.Application.Common;

namespace Pms.Infrastructure.Security;

/// <summary>
/// In-memory login throttle: <see cref="MaxFailures"/> failures within
/// <see cref="Window"/> lock the account for <see cref="LockDuration"/>.
/// State is per API instance (fine for the single-container deployment); move it
/// to a shared store (Redis/DB) before scaling the API horizontally.
/// </summary>
public sealed class LoginThrottle(TimeProvider clock) : ILoginThrottle
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    private sealed class Entry
    {
        public int Failures;
        public DateTimeOffset WindowStart;
        public DateTimeOffset? LockedUntil;
    }

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);

    public bool IsLocked(string key, out TimeSpan retryAfter)
    {
        retryAfter = TimeSpan.Zero;
        if (!_entries.TryGetValue(key, out var e)) return false;
        lock (e)
        {
            var now = clock.GetUtcNow();
            if (e.LockedUntil is { } until && until > now)
            {
                retryAfter = until - now;
                return true;
            }
            return false;
        }
    }

    public void RegisterFailure(string key)
    {
        var now = clock.GetUtcNow();
        var e = _entries.GetOrAdd(key, _ => new Entry { WindowStart = now });
        lock (e)
        {
            // A new window starts after the previous one (or a served lock) expired.
            if (now - e.WindowStart > Window || e.LockedUntil is { } until && until <= now)
            {
                e.Failures = 0;
                e.WindowStart = now;
                e.LockedUntil = null;
            }
            e.Failures++;
            if (e.Failures >= MaxFailures)
                e.LockedUntil = now + LockDuration;
        }
        PruneIfLarge(now);
    }

    public void Reset(string key) => _entries.TryRemove(key, out _);

    /// <summary>Bounds memory if someone sprays random e-mails.</summary>
    private void PruneIfLarge(DateTimeOffset now)
    {
        if (_entries.Count < 10_000) return;
        foreach (var (k, e) in _entries)
            if (now - e.WindowStart > Window && (e.LockedUntil is null || e.LockedUntil <= now))
                _entries.TryRemove(k, out _);
    }
}
