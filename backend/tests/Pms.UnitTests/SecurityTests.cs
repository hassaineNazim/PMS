using FluentAssertions;
using Pms.Infrastructure.Security;
using Xunit;

namespace Pms.UnitTests;

public class LoginThrottleTests
{
    private sealed class FakeClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private const string Key = "demo|admin@demo.com";

    [Fact]
    public void Account_is_locked_after_max_failures()
    {
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var throttle = new LoginThrottle(clock);

        for (var i = 0; i < LoginThrottle.MaxFailures - 1; i++) throttle.RegisterFailure(Key);
        throttle.IsLocked(Key, out _).Should().BeFalse();

        throttle.RegisterFailure(Key);
        throttle.IsLocked(Key, out var retry).Should().BeTrue();
        retry.Should().Be(LoginThrottle.LockDuration);
    }

    [Fact]
    public void Lock_expires_after_lock_duration()
    {
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var throttle = new LoginThrottle(clock);
        for (var i = 0; i < LoginThrottle.MaxFailures; i++) throttle.RegisterFailure(Key);

        clock.Now += LoginThrottle.LockDuration + TimeSpan.FromSeconds(1);

        throttle.IsLocked(Key, out _).Should().BeFalse();
        throttle.RegisterFailure(Key); // a fresh window starts: one failure is not a lock
        throttle.IsLocked(Key, out _).Should().BeFalse();
    }

    [Fact]
    public void Old_failures_outside_the_window_do_not_count()
    {
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var throttle = new LoginThrottle(clock);
        for (var i = 0; i < LoginThrottle.MaxFailures - 1; i++) throttle.RegisterFailure(Key);

        clock.Now += LoginThrottle.Window + TimeSpan.FromSeconds(1);
        throttle.RegisterFailure(Key);

        throttle.IsLocked(Key, out _).Should().BeFalse();
    }

    [Fact]
    public void Successful_login_resets_the_counter_and_keys_are_independent()
    {
        var throttle = new LoginThrottle(new FakeClock(DateTimeOffset.UtcNow));
        for (var i = 0; i < LoginThrottle.MaxFailures - 1; i++) throttle.RegisterFailure(Key);
        throttle.Reset(Key);
        throttle.RegisterFailure(Key);
        throttle.IsLocked(Key, out _).Should().BeFalse();

        for (var i = 0; i < LoginThrottle.MaxFailures; i++) throttle.RegisterFailure("other|x@y.z");
        throttle.IsLocked(Key, out _).Should().BeFalse();
    }
}

public class JwtSecretTests
{
    [Theory]
    [InlineData("")]
    [InlineData(JwtOptions.DevelopmentPlaceholder)]
    [InlineData("change_me_but_long_enough_to_pass_length_check")]
    [InlineData("too-short-secret")]
    public void Unsafe_secrets_are_rejected(string secret) =>
        new JwtOptions { Secret = secret }.GetProductionSecretProblem().Should().NotBeNull();

    [Fact]
    public void Long_random_secret_is_accepted() =>
        new JwtOptions { Secret = "Q7mZ2xK9vR4tL8pW3nB6yH1cF5dJ0sGaEu" }.GetProductionSecretProblem().Should().BeNull();
}
