using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Pms.Infrastructure.Security;

public sealed record TrustedDevice(Guid UserId, string DeviceId);

/// <summary>
/// Signs and checks the "known device" cookie given to a browser after a successful
/// login. It grants no access: it only gives that browser its own failure counter.
/// </summary>
public sealed class DeviceTokenService(IOptions<JwtOptions> options, TimeProvider clock)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(180);

    // Dedicated key derived from the JWT secret, so neither token can pass for the other.
    private readonly byte[] _key = HMACSHA256.HashData(
        Encoding.UTF8.GetBytes(options.Value.Secret), "pms-trusted-device-v1"u8);

    public static string NewDeviceId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public string Issue(TrustedDevice device)
    {
        var expires = (clock.GetUtcNow() + Lifetime).ToUnixTimeSeconds();
        var payload = string.Create(CultureInfo.InvariantCulture, $"{device.UserId:N}.{device.DeviceId}.{expires}");
        return $"{payload}.{Sign(payload)}";
    }

    /// <summary>Returns the device, or null when the token is forged, malformed or expired.</summary>
    public TrustedDevice? Validate(string? token)
    {
        var parts = token?.Split('.');
        if (parts is not { Length: 4 }) return null;

        var expected = Sign($"{parts[0]}.{parts[1]}.{parts[2]}");
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(parts[3])))
            return null;

        return Guid.TryParseExact(parts[0], "N", out var userId)
               && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var expires)
               && expires > clock.GetUtcNow().ToUnixTimeSeconds()
            ? new TrustedDevice(userId, parts[1])
            : null;
    }

    private string Sign(string payload) =>
        Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(payload)));
}
