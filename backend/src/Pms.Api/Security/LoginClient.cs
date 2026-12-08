using System.Net;
using System.Net.Sockets;
using Pms.Application.Common;
using Pms.Infrastructure.Security;

namespace Pms.Api.Security;

/// <summary>
/// Identifies the browser behind a login request, through one signed cookie per
/// account so that receptionists sharing a computer are all recognised on it.
/// </summary>
public class LoginClient(IHttpContextAccessor accessor, DeviceTokenService tokens) : ILoginClient
{
    private const string CookiePrefix = "pms_device_";

    private HttpContext Context => accessor.HttpContext
        ?? throw new InvalidOperationException("No current HTTP request.");

    public string Address => GetAddress(Context);

    public string? GetTrustedDeviceId(Guid userId) =>
        tokens.Validate(Context.Request.Cookies[CookieName(userId)]) is { } device && device.UserId == userId
            ? device.DeviceId
            : null;

    public void TrustDevice(Guid userId)
    {
        var deviceId = GetTrustedDeviceId(userId) ?? DeviceTokenService.NewDeviceId();
        Context.Response.Cookies.Append(CookieName(userId), tokens.Issue(new TrustedDevice(userId, deviceId)),
            new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Strict,
                Secure = Context.Request.IsHttps,
                Path = "/api/auth",
                MaxAge = DeviceTokenService.Lifetime,
                IsEssential = true
            });
    }

    /// <summary>
    /// Rate-limit bucket: a known device has its own, so a flood coming from the same
    /// address (guest Wi-Fi, NAT, Docker gateway) does not block the front desk.
    /// </summary>
    public static string GetRateLimitPartition(HttpContext context)
    {
        var tokens = context.RequestServices.GetRequiredService<DeviceTokenService>();
        foreach (var (name, value) in context.Request.Cookies)
            if (name.StartsWith(CookiePrefix, StringComparison.Ordinal) && tokens.Validate(value) is { } device)
                return $"device:{device.DeviceId}";
        return $"address:{GetAddress(context)}";
    }

    private static string CookieName(Guid userId) => $"{CookiePrefix}{userId:N}";

    private static string GetAddress(HttpContext context)
    {
        var ip = context.Connection.RemoteIpAddress;
        if (ip is null) return "unknown";
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily != AddressFamily.InterNetworkV6) return ip.ToString();

        // One IPv6 subscriber owns a whole /64: count it as a single address.
        var bytes = ip.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return $"{new IPAddress(bytes)}/64";
    }
}
