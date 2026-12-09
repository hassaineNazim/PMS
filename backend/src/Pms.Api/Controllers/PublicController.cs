using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Pms.Application.Features.BookingEngine;
using Pms.Application.Features.Channels;

namespace Pms.Api.Controllers;

/// <summary>Anonymous endpoints: the hotel booking engine and the channel webhooks.</summary>
[ApiController]
[Route("api/public")]
[AllowAnonymous]
[EnableRateLimiting("public")]
public class PublicController(IBookingEngineService engine, IChannelService channels) : ControllerBase
{
    [HttpGet("hotels/{slug}")]
    public async Task<ActionResult<HotelInfoDto>> Hotel(string slug, CancellationToken ct)
        => Ok(await engine.GetHotelAsync(slug, ct));

    [HttpGet("hotels/{slug}/availability")]
    public async Task<ActionResult<PublicSearchResultDto>> Availability(string slug, [FromQuery] DateOnly checkIn,
        [FromQuery] DateOnly checkOut, [FromQuery] int adults = 2, [FromQuery] int children = 0, CancellationToken ct = default)
        => Ok(await engine.SearchAsync(slug, checkIn, checkOut, adults, children, ct));

    [HttpPost("hotels/{slug}/bookings")]
    public async Task<ActionResult<PublicBookingConfirmationDto>> Book(string slug, PublicBookingRequest request, CancellationToken ct)
        => Ok(await engine.BookAsync(slug, request, ct));

    /// <summary>
    /// Reservation messages from a channel. Headers: X-Pms-Timestamp (unix seconds) and
    /// X-Pms-Signature = hex HMAC-SHA256(secret, timestamp + "." + raw body).
    /// </summary>
    [HttpPost("channels/{slug}/{channelCode}/reservations")]
    [RequestSizeLimit(256 * 1024)]
    public async Task<ActionResult<InboundResultDto>> ChannelReservation(string slug, string channelCode, CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(ct);
        var result = await channels.ReceiveAsync(slug, channelCode,
            Request.Headers["X-Pms-Timestamp"].ToString(), Request.Headers["X-Pms-Signature"].ToString(), body, ct);
        return result.Accepted ? Ok(result) : UnprocessableEntity(result);
    }
}
