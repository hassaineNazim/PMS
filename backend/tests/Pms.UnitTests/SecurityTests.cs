using FluentAssertions;
using Microsoft.Extensions.Options;
using Pms.Infrastructure.Security;
using Xunit;

namespace Pms.UnitTests;

public class DeviceTokenTests
{
    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly FakeClock _clock = new();
    private readonly TrustedDevice _device = new(Guid.NewGuid(), DeviceTokenService.NewDeviceId());

    private DeviceTokenService Service(string secret = "unit_tests_secret_key_at_least_32_chars!!") =>
        new(Options.Create(new JwtOptions { Secret = secret }), _clock);

    [Fact]
    public void Issued_token_is_recognised() =>
        Service().Validate(Service().Issue(_device)).Should().Be(_device);

    [Fact]
    public void Token_cannot_be_moved_to_another_account()
    {
        var parts = Service().Issue(_device).Split('.');
        parts[0] = Guid.NewGuid().ToString("N");
        Service().Validate(string.Join('.', parts)).Should().BeNull();
    }

    [Fact]
    public void Token_signed_with_another_secret_is_rejected() =>
        Service().Validate(Service("another_secret_key_of_at_least_32_chars!!").Issue(_device)).Should().BeNull();

    [Fact]
    public void Expired_token_is_rejected()
    {
        var token = Service().Issue(_device);
        _clock.Now += DeviceTokenService.Lifetime + TimeSpan.FromSeconds(1);
        Service().Validate(token).Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a.b.c")]
    [InlineData("a.b.c.d")]
    public void Malformed_token_is_rejected(string? token) =>
        Service().Validate(token).Should().BeNull();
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
