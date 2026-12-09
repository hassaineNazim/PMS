using Pms.Domain.Common;
using Pms.Domain.Enums;

namespace Pms.Domain.Entities;

/// <summary>
/// A distribution channel (Booking.com, Expedia… usually through a channel
/// manager). Reservations arrive on a signed webhook; availability, rates and
/// restrictions (ARI) are pushed to <see cref="PushUrl"/>.
/// </summary>
public class Channel : TenantEntity
{
    /// <summary>Short code used in the inbound URL, e.g. BOOKING.</summary>
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public decimal CommissionPercent { get; set; }

    /// <summary>Shared secret signing the messages in both directions (HMAC-SHA256).</summary>
    public string Secret { get; set; } = string.Empty;

    /// <summary>Endpoint receiving the ARI updates (null = pull only).</summary>
    public string? PushUrl { get; set; }
    public string? PushApiKey { get; set; }

    public DateTimeOffset? LastPushAt { get; set; }
    public bool? LastPushSuccess { get; set; }
    public string? LastPushError { get; set; }

    /// <summary>Hash of the last ARI payload sent, to skip identical pushes.</summary>
    public string? LastPushHash { get; set; }

    public List<ChannelMapping> Mappings { get; set; } = [];
}

/// <summary>Maps one sellable product (room type + rate plan) to the channel's codes.</summary>
public class ChannelMapping : TenantEntity
{
    public Guid ChannelId { get; set; }
    public Channel? Channel { get; set; }

    public RoomType RoomType { get; set; }

    /// <summary>Null = the built-in public rate (room/season prices).</summary>
    public Guid? RatePlanId { get; set; }

    public string ExternalRoomCode { get; set; } = string.Empty;
    public string ExternalRateCode { get; set; } = string.Empty;
}

/// <summary>Log of the messages exchanged with a channel (troubleshooting, idempotency).</summary>
public class ChannelMessage : TenantEntity
{
    public Guid ChannelId { get; set; }
    public ChannelMessageType Type { get; set; }
    public bool Inbound { get; set; }
    public string? ExternalReference { get; set; }
    public bool Success { get; set; }
    public string? Error { get; set; }

    /// <summary>JSON payload (truncated).</summary>
    public string? Payload { get; set; }

    public Guid? ReservationId { get; set; }
}
