using System.Net;
using System.Net.Sockets;
using System.Text;
using Pms.Application.Features.Channels;

namespace Pms.Infrastructure.Integrations.Channels;

/// <summary>
/// Posts the signed ARI payload to the channel endpoint. Refuses addresses inside
/// the hotel network (loopback, private, link-local) so a channel URL can't be used
/// to reach internal services.
/// </summary>
public class HttpChannelPushClient(HttpClient http) : IChannelPushClient
{
    public async Task<(bool Success, string? Error)> PushAsync(string url, string? apiKey, string body, string timestamp,
        string signature, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return (false, "The push URL must be an absolute https:// address.");

        IPAddress[] addresses;
        try { addresses = await Dns.GetHostAddressesAsync(uri.DnsSafeHost, ct); }
        catch (SocketException ex) { return (false, $"DNS: {ex.Message}"); }
        if (addresses.Length == 0 || addresses.Any(IsInternal))
            return (false, "The push URL points to an internal address.");

        using var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Pms-Timestamp", timestamp);
        request.Headers.Add("X-Pms-Signature", signature);
        if (!string.IsNullOrEmpty(apiKey)) request.Headers.Add("X-Api-Key", apiKey);

        using var response = await http.SendAsync(request, ct);
        if (response.IsSuccessStatusCode) return (true, null);
        var text = await response.Content.ReadAsStringAsync(ct);
        return (false, $"HTTP {(int)response.StatusCode}: {(text.Length > 300 ? text[..300] : text)}");
    }

    public static bool IsInternal(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) return true;
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || b[0] == 127 || b[0] == 0
               || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
               || (b[0] == 192 && b[1] == 168)
               || (b[0] == 169 && b[1] == 254)
               || (b[0] == 100 && b[1] >= 64 && b[1] <= 127);
    }
}
