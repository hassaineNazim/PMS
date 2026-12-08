using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pms.Application.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Infrastructure.Persistence;
using Pms.Infrastructure.Security;
using Xunit;

namespace Pms.IntegrationTests;

/// <summary>Login brute-force protection, end to end and on a real PostgreSQL.</summary>
public class LoginProtectionTests(PmsApiFactory factory) : IClassFixture<PmsApiFactory>
{
    private const string Password = "correct-password";
    private static int _nextAddress;

    /// <summary>Address never used by another test (the rate limiter is per address).</summary>
    private static string NewAddress() => $"203.0.113.{Interlocked.Increment(ref _nextAddress)}";

    private async Task<string> CreateUserAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = await db.Tenants.SingleAsync(t => t.Slug == "demo");
        var email = $"{Guid.NewGuid():N}@demo.com";
        db.Users.Add(new User
        {
            TenantId = tenant.Id, Email = email, FullName = "Test", Role = UserRole.Receptionist, IsActive = true,
            PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash(Password)
        });
        await db.SaveChangesAsync();
        return email;
    }

    private static async Task<HttpStatusCode> LoginAsync(
        HttpClient browser, string email, string password, string address, string? slug = "demo")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { email, password, tenantSlug = slug })
        };
        request.Headers.Add("X-Forwarded-For", address);
        using var response = await browser.SendAsync(request);
        return response.StatusCode;
    }

    private static async Task FailAsync(HttpClient browser, string email, string address, int times)
    {
        for (var i = 0; i < times; i++)
            (await LoginAsync(browser, email, "wrong", address)).Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Attacker_on_the_same_address_cannot_lock_out_a_known_device()
    {
        var email = await CreateUserAsync();
        var address = NewAddress();
        var frontDesk = factory.CreateClient();
        (await LoginAsync(frontDesk, email, Password, address)).Should().Be(HttpStatusCode.OK);

        var attacker = factory.CreateClient();
        await FailAsync(attacker, email, address, LoginThrottle.MaxFailuresPerSource);

        // Blocked even with the right password, and then rate limited as well…
        for (var i = 0; i < 10; i++)
            (await LoginAsync(attacker, email, Password, address)).Should().Be(HttpStatusCode.TooManyRequests);
        // …while the front desk is unaffected.
        (await LoginAsync(frontDesk, email, Password, address)).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Attacker_does_not_block_a_new_device_on_another_address()
    {
        var email = await CreateUserAsync();
        await FailAsync(factory.CreateClient(), email, NewAddress(), LoginThrottle.MaxFailuresPerSource);

        (await LoginAsync(factory.CreateClient(), email, Password, NewAddress())).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Distributed_attack_is_stopped_but_known_devices_still_work()
    {
        var email = await CreateUserAsync();
        var known = factory.CreateClient();
        (await LoginAsync(known, email, Password, NewAddress())).Should().Be(HttpStatusCode.OK);

        var attacker = factory.CreateClient();
        const int addresses = LoginThrottle.MaxUnknownDeviceFailuresPerAccount / LoginThrottle.MaxFailuresPerSource;
        for (var i = 0; i < addresses; i++)
            await FailAsync(attacker, email, NewAddress(), LoginThrottle.MaxFailuresPerSource);

        (await LoginAsync(attacker, email, Password, NewAddress())).Should().Be(HttpStatusCode.TooManyRequests);
        (await LoginAsync(known, email, Password, NewAddress())).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Known_device_is_limited_too()
    {
        var email = await CreateUserAsync();
        var browser = factory.CreateClient();
        (await LoginAsync(browser, email, Password, NewAddress())).Should().Be(HttpStatusCode.OK);

        await FailAsync(browser, email, NewAddress(), LoginThrottle.MaxFailuresPerSource);

        // Changing address does not help: the counter follows the device.
        (await LoginAsync(browser, email, Password, NewAddress())).Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Omitting_the_slug_does_not_give_extra_attempts()
    {
        var email = await CreateUserAsync();
        var address = NewAddress();
        var attacker = factory.CreateClient();
        await FailAsync(attacker, email, address, LoginThrottle.MaxFailuresPerSource);

        (await LoginAsync(attacker, email, "wrong", address, slug: null)).Should().Be(HttpStatusCode.TooManyRequests);
    }

    // ---- Counter rules, with a controlled clock ----

    private sealed class FakeClock : TimeProvider
    {
        // Whole seconds: PostgreSQL stores microseconds, .NET has 100 ns ticks.
        public DateTimeOffset Now { get; set; } = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static LoginAttempt NewAttempt() => new($"test:{Guid.NewGuid():N}", null, "198.51.100.1");

    private async Task<T> WithThrottleAsync<T>(TimeProvider clock, Func<LoginThrottle, Task<T>> action)
    {
        using var scope = factory.Services.CreateScope();
        return await action(new LoginThrottle(scope.ServiceProvider.GetRequiredService<AppDbContext>(), clock));
    }

    private Task<TimeSpan?> RetryAfterAsync(TimeProvider clock, LoginAttempt a) =>
        WithThrottleAsync(clock, t => t.GetRetryAfterAsync(a));

    private Task FailAsync(TimeProvider clock, LoginAttempt a) =>
        WithThrottleAsync(clock, async t => { await t.RegisterFailureAsync(a); return true; });

    [Fact]
    public async Task Lock_starts_at_the_limit_and_expires()
    {
        var clock = new FakeClock();
        var attempt = NewAttempt();
        for (var i = 0; i < LoginThrottle.MaxFailuresPerSource - 1; i++) await FailAsync(clock, attempt);
        (await RetryAfterAsync(clock, attempt)).Should().BeNull();

        // The last failure comes late in the window: the lock must still last in full.
        clock.Now += LoginThrottle.Window - TimeSpan.FromMinutes(1);
        await FailAsync(clock, attempt);
        (await RetryAfterAsync(clock, attempt)).Should().Be(LoginThrottle.LockDuration);
        clock.Now += LoginThrottle.LockDuration - TimeSpan.FromSeconds(1);
        (await RetryAfterAsync(clock, attempt)).Should().Be(TimeSpan.FromSeconds(1));

        clock.Now += TimeSpan.FromSeconds(1);
        (await RetryAfterAsync(clock, attempt)).Should().BeNull();
        await FailAsync(clock, attempt); // fresh window: one failure is not a lock
        (await RetryAfterAsync(clock, attempt)).Should().BeNull();
    }

    [Fact]
    public async Task Old_failures_and_failures_before_a_success_do_not_count()
    {
        var clock = new FakeClock();
        var attempt = NewAttempt();
        for (var i = 0; i < LoginThrottle.MaxFailuresPerSource - 1; i++) await FailAsync(clock, attempt);
        clock.Now += LoginThrottle.Window;
        for (var i = 0; i < LoginThrottle.MaxFailuresPerSource - 1; i++) await FailAsync(clock, attempt);
        (await RetryAfterAsync(clock, attempt)).Should().BeNull();

        await WithThrottleAsync(clock, async t => { await t.ResetAsync(attempt); return true; });
        await FailAsync(clock, attempt);
        (await RetryAfterAsync(clock, attempt)).Should().BeNull();
    }

    [Fact]
    public async Task Parallel_failures_are_all_counted()
    {
        var clock = new FakeClock();
        var attempt = NewAttempt();
        await Task.WhenAll(Enumerable.Range(0, LoginThrottle.MaxFailuresPerSource).Select(_ => FailAsync(clock, attempt)));
        (await RetryAfterAsync(clock, attempt)).Should().Be(LoginThrottle.LockDuration);
    }
}
