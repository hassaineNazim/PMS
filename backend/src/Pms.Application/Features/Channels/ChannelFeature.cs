using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Features.Inventory;
using Pms.Application.Features.Pricing;
using Pms.Application.Features.Reservations;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;

namespace Pms.Application.Features.Channels;

// ---------------------------------------------------------------- DTOs

public record ChannelMappingDto(Guid Id, RoomType RoomType, Guid? RatePlanId, string? RatePlanCode,
    string ExternalRoomCode, string ExternalRateCode);

public record ChannelDto(Guid Id, string Code, string Name, bool IsActive, decimal CommissionPercent, string? PushUrl,
    bool HasPushApiKey, string SecretHint, DateTimeOffset? LastPushAt, bool? LastPushSuccess, string? LastPushError,
    IReadOnlyList<ChannelMappingDto> Mappings);

public record MappingRequest(RoomType RoomType, Guid? RatePlanId, string ExternalRoomCode, string ExternalRateCode);

/// <param name="PushApiKey">null = keep the current key, "" = remove it.</param>
public record SaveChannelRequest(string Code, string Name, bool IsActive, decimal CommissionPercent, string? PushUrl,
    string? PushApiKey, IReadOnlyList<MappingRequest> Mappings);

public class SaveChannelValidator : AbstractValidator<SaveChannelRequest>
{
    public SaveChannelValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20).Matches("^[A-Za-z0-9_-]+$")
            .WithMessage("The code may only contain letters, digits, '-' and '_'.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.CommissionPercent).InclusiveBetween(0, 100);
        RuleFor(x => x.PushUrl).Must(u => u is null || u.Length == 0 ||
                (Uri.TryCreate(u, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps))
            .WithMessage("The push URL must be an absolute https:// address.");
        RuleFor(x => x.Mappings).NotNull();
        RuleForEach(x => x.Mappings).ChildRules(m =>
        {
            m.RuleFor(x => x.ExternalRoomCode).NotEmpty().MaximumLength(50);
            m.RuleFor(x => x.ExternalRateCode).NotEmpty().MaximumLength(50);
        });
    }
}

public record ChannelSecretDto(string Secret);

public record ChannelMessageDto(Guid Id, DateTimeOffset CreatedAt, ChannelMessageType Type, bool Inbound,
    string? ExternalReference, bool Success, string? Error, Guid? ReservationId, string? Payload);

/// <summary>Availability, rate and restrictions of one mapped product on one night.</summary>
public record AriDay(DateOnly Date, int Available, decimal Rate, int? MinStay, int? MaxStay,
    bool ClosedToArrival, bool ClosedToDeparture, bool StopSell);

public record AriProduct(string RoomCode, string RateCode, IReadOnlyList<AriDay> Days);

public record AriPayload(string Hotel, string Channel, string Currency, DateOnly From, DateOnly To,
    DateTimeOffset GeneratedAt, IReadOnlyList<AriProduct> Products);

public record PushResultDto(bool Success, bool Skipped, string? Error, int Products);

// Inbound reservation message (generic channel-manager format, JSON camelCase).
public record InboundGuest(string FirstName, string LastName, string? Email, string? Phone, string? Nationality, string? Language);

public record InboundReservation(
    string Type, string Reference, string? RoomCode, string? RateCode,
    DateOnly? CheckIn, DateOnly? CheckOut, int Adults, int Children,
    InboundGuest? Guest, decimal? TotalAmount, string? Notes, string? GuaranteeReference);

public record InboundResultDto(bool Accepted, bool Duplicate, string? ConfirmationCode, Guid? ReservationId, string? Error);

/// <summary>Sends an ARI payload to a channel endpoint.</summary>
public interface IChannelPushClient
{
    Task<(bool Success, string? Error)> PushAsync(string url, string? apiKey, string body, string timestamp,
        string signature, CancellationToken ct = default);
}

public interface IChannelService
{
    Task<IReadOnlyList<ChannelDto>> GetAllAsync(CancellationToken ct = default);
    Task<ChannelDto> CreateAsync(SaveChannelRequest request, CancellationToken ct = default);
    Task<ChannelDto> UpdateAsync(Guid id, SaveChannelRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);

    /// <summary>Returns the shared secret (shown once after creation or regeneration).</summary>
    Task<ChannelSecretDto> RegenerateSecretAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<ChannelMessageDto>> GetMessagesAsync(Guid id, int take = 100, CancellationToken ct = default);
    Task<AriPayload> BuildAriAsync(Guid id, DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>Pushes the next <paramref name="days"/> days of ARI; identical payloads are skipped unless forced.</summary>
    Task<PushResultDto> PushAsync(Guid id, int days = 365, bool force = false, CancellationToken ct = default);

    /// <summary>
    /// Handles a signed reservation message from a channel. Anonymous: the hotel and
    /// channel come from the URL and the HMAC signature proves the sender.
    /// </summary>
    Task<InboundResultDto> ReceiveAsync(string hotelSlug, string channelCode, string timestamp, string signature,
        string body, CancellationToken ct = default);
}

public static class ChannelSignature
{
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    /// <summary>Hex HMAC-SHA256 of "timestamp.body" with the channel secret.</summary>
    public static string Compute(string secret, string timestamp, string body)
    {
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}"));
        return Convert.ToHexString(mac).ToLowerInvariant();
    }

    public static bool Verify(string secret, string timestamp, string body, string signature, DateTimeOffset now)
    {
        if (!long.TryParse(timestamp, out var unix)) return false;
        var sent = DateTimeOffset.FromUnixTimeSeconds(unix);
        if ((now - sent).Duration() > Tolerance) return false;
        var expected = Encoding.ASCII.GetBytes(Compute(secret, timestamp, body));
        var given = Encoding.ASCII.GetBytes((signature ?? "").Trim().ToLowerInvariant().Replace("sha256=", ""));
        return CryptographicOperations.FixedTimeEquals(expected, given);
    }
}

public class ChannelService(
    IApplicationDbContext db,
    ICurrentTenant tenant,
    IInventoryService inventory,
    IPricingService pricing,
    IReservationService reservations,
    IChannelPushClient pushClient,
    TimeProvider clock) : IChannelService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private const int MaxPayloadLog = 8000;

    public async Task<IReadOnlyList<ChannelDto>> GetAllAsync(CancellationToken ct = default)
    {
        var channels = await db.Channels.Include(c => c.Mappings).OrderBy(c => c.Name).ToListAsync(ct);
        var plans = await db.RatePlans.ToDictionaryAsync(p => p.Id, p => p.Code, ct);
        return channels.Select(c => Map(c, plans)).ToList();
    }

    public async Task<ChannelDto> CreateAsync(SaveChannelRequest r, CancellationToken ct = default)
    {
        await ValidateAsync(r, null, ct);
        var channel = new Channel { TenantId = tenant.TenantId, Secret = HotelData.RandomSecret() };
        Apply(channel, r);
        db.Channels.Add(channel);
        await db.SaveChangesAsync(ct);
        return await GetAsync(channel.Id, ct);
    }

    public async Task<ChannelDto> UpdateAsync(Guid id, SaveChannelRequest r, CancellationToken ct = default)
    {
        var channel = await LoadAsync(id, ct);
        await ValidateAsync(r, id, ct);
        db.ChannelMappings.RemoveRange(channel.Mappings);
        channel.Mappings.Clear();
        Apply(channel, r);
        channel.LastPushHash = null; // mappings may have changed: next push is full
        channel.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var channel = await LoadAsync(id, ct);
        if (await db.Reservations.AnyAsync(r => r.ChannelId == id, ct))
            throw new BusinessRuleException("Reservations came from this channel: deactivate it instead.");
        db.ChannelMessages.RemoveRange(await db.ChannelMessages.Where(m => m.ChannelId == id).ToListAsync(ct));
        db.Channels.Remove(channel);
        await db.SaveChangesAsync(ct);
    }

    public async Task<ChannelSecretDto> RegenerateSecretAsync(Guid id, CancellationToken ct = default)
    {
        var channel = await LoadAsync(id, ct);
        channel.Secret = HotelData.RandomSecret();
        db.Audit(tenant.TenantId, "channel_secret_regenerated", nameof(Channel), id, new { channel.Code });
        await db.SaveChangesAsync(ct);
        return new ChannelSecretDto(channel.Secret);
    }

    public async Task<IReadOnlyList<ChannelMessageDto>> GetMessagesAsync(Guid id, int take = 100, CancellationToken ct = default) =>
        (await db.ChannelMessages.Where(m => m.ChannelId == id).OrderByDescending(m => m.CreatedAt)
            .Take(Math.Clamp(take, 1, 500)).ToListAsync(ct))
        .Select(m => new ChannelMessageDto(m.Id, m.CreatedAt, m.Type, m.Inbound, m.ExternalReference, m.Success,
            m.Error, m.ReservationId, m.Payload)).ToList();

    public async Task<AriPayload> BuildAriAsync(Guid id, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        if (to <= from) throw new BusinessRuleException("The end date must be after the start date.");
        if (to.DayNumber - from.DayNumber > 731) throw new BusinessRuleException("At most two years at once.");
        var channel = await LoadAsync(id, ct);
        var t = await db.TenantAsync(tenant.TenantId, ct);

        var cells = await inventory.GetAsync(from, to, ct);
        var restrictions = await db.RateRestrictions.Where(r => r.Date >= from && r.Date < to).ToListAsync(ct);
        var plans = await db.RatePlans.ToDictionaryAsync(p => p.Id, ct);
        var reference = await db.Rooms.Where(r => r.Status != RoomStatus.OutOfService)
            .GroupBy(r => r.Type).Select(g => new { Type = g.Key, Price = g.Min(r => r.PricePerNight) })
            .ToDictionaryAsync(x => x.Type, x => x.Price, ct);

        var products = new List<AriProduct>();
        foreach (var m in channel.Mappings)
        {
            if (!reference.TryGetValue(m.RoomType, out var basePrice)) continue;
            RatePlan? plan = null;
            if (m.RatePlanId is Guid pid && !plans.TryGetValue(pid, out plan)) continue;
            var rates = await pricing.GetNightlyRatesAsync(m.RoomType, basePrice, from, to, plan, ct);

            var days = new List<AriDay>();
            var i = 0;
            for (var day = from; day < to; day = day.AddDays(1), i++)
            {
                var cell = cells.First(c => c.RoomType == m.RoomType && c.Date == day);
                var rules = restrictions.Where(r => r.Date == day && r.AppliesTo(m.RatePlanId, m.RoomType)).ToList();
                var inactive = plan is { IsActive: false };
                var minStay = Max(rules.Select(r => r.MinStay).Append(plan?.MinNights is > 1 ? plan.MinNights : null));
                var maxStay = Min(rules.Select(r => r.MaxStay).Append(plan?.MaxNights));
                days.Add(new AriDay(day, cell.Available, rates[i], minStay, maxStay,
                    rules.Any(r => r.ClosedToArrival), rules.Any(r => r.ClosedToDeparture),
                    inactive || rules.Any(r => r.StopSell)));
            }
            products.Add(new AriProduct(m.ExternalRoomCode, m.ExternalRateCode, days));
        }
        return new AriPayload(t.Slug, channel.Code, t.Currency, from, to, clock.GetUtcNow(), products);
    }

    public async Task<PushResultDto> PushAsync(Guid id, int days = 365, bool force = false, CancellationToken ct = default)
    {
        var channel = await LoadAsync(id, ct);
        if (string.IsNullOrWhiteSpace(channel.PushUrl))
            throw new BusinessRuleException("No push URL configured for this channel.");
        if (!channel.IsActive) throw new BusinessRuleException("The channel is inactive.");

        var t = await db.TenantAsync(tenant.TenantId, ct);
        var from = t.BusinessDate;
        var ari = await BuildAriAsync(id, from, from.AddDays(Math.Clamp(days, 1, 731)), ct);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(ari with { GeneratedAt = default }, Json))));
        if (!force && hash == channel.LastPushHash)
            return new PushResultDto(true, true, null, ari.Products.Count);

        var body = JsonSerializer.Serialize(ari, Json);
        var timestamp = clock.GetUtcNow().ToUnixTimeSeconds().ToString();
        var signature = ChannelSignature.Compute(channel.Secret, timestamp, body);
        (bool Success, string? Error) result;
        try
        {
            result = await pushClient.PushAsync(channel.PushUrl!, channel.PushApiKey, body, timestamp, signature, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            result = (false, ex.Message);
        }

        channel.LastPushAt = clock.GetUtcNow();
        channel.LastPushSuccess = result.Success;
        channel.LastPushError = result.Error is { Length: > 500 } e ? e[..500] : result.Error;
        if (result.Success) channel.LastPushHash = hash;
        db.ChannelMessages.Add(new ChannelMessage
        {
            TenantId = tenant.TenantId, ChannelId = id, Type = ChannelMessageType.AriPush, Inbound = false,
            Success = result.Success, Error = channel.LastPushError,
            Payload = JsonSerializer.Serialize(new { ari.From, ari.To, products = ari.Products.Count })
        });
        await db.SaveChangesAsync(ct);
        return new PushResultDto(result.Success, false, result.Error, ari.Products.Count);
    }

    public async Task<InboundResultDto> ReceiveAsync(string hotelSlug, string channelCode, string timestamp,
        string signature, string body, CancellationToken ct = default)
    {
        var slug = (hotelSlug ?? "").Trim().ToLowerInvariant();
        var t = await db.Tenants.IgnoreQueryFilters().Include(x => x.License).FirstOrDefaultAsync(x => x.Slug == slug, ct);
        if (t is null || !t.IsActive || t.License is null || !t.License.IsValid(DateTimeOffset.UtcNow))
            throw new NotFoundException("Hotel", slug);

        using var _ = tenant.BeginScope(t.Id);
        var code = (channelCode ?? "").Trim().ToUpperInvariant();
        var channel = await db.Channels.Include(c => c.Mappings).FirstOrDefaultAsync(c => c.Code == code && c.IsActive, ct)
            ?? throw new NotFoundException(nameof(Channel), code);

        // Nothing is read from the body before the signature is checked.
        if (!ChannelSignature.Verify(channel.Secret, timestamp, body, signature, clock.GetUtcNow()))
            throw new UnauthorizedException("Invalid or expired signature.");

        InboundReservation? message;
        try { message = JsonSerializer.Deserialize<InboundReservation>(body, Json); }
        catch (JsonException ex) { return await LogAsync(channel, ChannelMessageType.NewBooking, null, body, null, "Invalid JSON: " + ex.Message, ct); }
        if (message is null || string.IsNullOrWhiteSpace(message.Reference))
            return await LogAsync(channel, ChannelMessageType.NewBooking, null, body, null, "Missing reference.", ct);

        var type = message.Type?.Trim().ToLowerInvariant() switch
        {
            "new" or "newbooking" or "booking" => ChannelMessageType.NewBooking,
            "modify" or "modification" => ChannelMessageType.Modification,
            "cancel" or "cancellation" => ChannelMessageType.Cancellation,
            _ => (ChannelMessageType?)null
        };
        if (type is null)
            return await LogAsync(channel, ChannelMessageType.NewBooking, message.Reference, body, null, "Unknown message type.", ct);

        var reference = message.Reference.Trim();
        var existing = await db.Reservations.FirstOrDefaultAsync(r => r.ChannelId == channel.Id && r.ExternalReference == reference, ct);
        try
        {
            switch (type)
            {
                case ChannelMessageType.NewBooking:
                    if (existing is not null) // retried delivery: same answer, nothing created
                        return new InboundResultDto(true, true, existing.ConfirmationCode, existing.Id, null);
                    var created = await CreateAsync(channel, t, message, reference, ct);
                    await LogAsync(channel, type.Value, reference, body, created.Id, null, ct);
                    return new InboundResultDto(true, false, created.ConfirmationCode, created.Id, null);

                case ChannelMessageType.Modification:
                    if (existing is null) throw new BusinessRuleException($"Unknown reservation {reference}.");
                    await ModifyAsync(channel, existing, message, ct);
                    await LogAsync(channel, type.Value, reference, body, existing.Id, null, ct);
                    return new InboundResultDto(true, false, existing.ConfirmationCode, existing.Id, null);

                default:
                    if (existing is null) throw new BusinessRuleException($"Unknown reservation {reference}.");
                    if (existing.Status == ReservationStatus.Cancelled)
                        return new InboundResultDto(true, true, existing.ConfirmationCode, existing.Id, null);
                    await reservations.CancelAsync(existing.Id, new CancelReservationRequest($"Annulée par {channel.Name}"), ct);
                    await LogAsync(channel, type.Value, reference, body, existing.Id, null, ct);
                    return new InboundResultDto(true, false, existing.ConfirmationCode, existing.Id, null);
            }
        }
        catch (DomainException ex)
        {
            db.DiscardPendingChanges();
            return await LogAsync(channel, type.Value, reference, body, existing?.Id, ex.Message, ct);
        }
    }

    private async Task<Reservation> CreateAsync(Channel channel, Tenant t, InboundReservation m, string reference, CancellationToken ct)
    {
        if (m.CheckIn is not DateOnly checkIn || m.CheckOut is not DateOnly checkOut)
            throw new BusinessRuleException("Check-in and check-out dates are required.");
        if (m.Guest is null || string.IsNullOrWhiteSpace(m.Guest.LastName))
            throw new BusinessRuleException("The guest name is required.");
        if (HotelData.LooksLikeCardNumber(m.GuaranteeReference) || HotelData.LooksLikeCardNumber(m.Notes))
            throw new BusinessRuleException(GuaranteeRules.NoCardNumber);

        var mapping = FindMapping(channel, m);
        var room = await inventory.FindFreeRoomAsync(mapping.RoomType, checkIn, checkOut, ct)
            ?? throw new ConflictException($"No free {mapping.RoomType} room for {checkIn:yyyy-MM-dd} – {checkOut:yyyy-MM-dd} (overbooking).");

        var guest = new Guest
        {
            TenantId = t.Id,
            FirstName = (m.Guest.FirstName ?? "").Trim(),
            LastName = m.Guest.LastName.Trim(),
            Email = m.Guest.Email?.Trim().ToLowerInvariant(),
            Phone = m.Guest.Phone?.Trim(),
            Nationality = m.Guest.Nationality?.Trim(),
            Language = m.Guest.Language is "en" or "ar" ? m.Guest.Language : "fr"
        };
        db.Guests.Add(guest);
        await db.SaveChangesAsync(ct);

        var nights = checkOut.DayNumber - checkIn.DayNumber;
        decimal? negotiated = m.TotalAmount is decimal total and > 0 && nights > 0 ? decimal.Round(total / nights, 2) : null;
        return await reservations.CreateFromDraftAsync(new ReservationDraft(
            guest.Id, room.Id, checkIn, checkOut, Math.Max(1, m.Adults), Math.Max(0, m.Children),
            MealPlan.RoomOnly, m.Notes?.Trim(), channel.Name, mapping.RatePlanId,
            GuaranteeType: string.IsNullOrWhiteSpace(m.GuaranteeReference) ? GuaranteeType.None : GuaranteeType.CreditCard,
            GuaranteeReference: m.GuaranteeReference,
            NegotiatedRate: negotiated, ChannelId: channel.Id, ExternalReference: reference,
            // The channel already applied its own conditions of sale.
            EnforceConditions: false), ct);
    }

    private async Task ModifyAsync(Channel channel, Reservation existing, InboundReservation m, CancellationToken ct)
    {
        if (existing.Status != ReservationStatus.Confirmed)
            throw new BusinessRuleException($"The reservation can no longer be modified ({existing.Status}).");
        var checkIn = m.CheckIn ?? existing.CheckIn;
        var checkOut = m.CheckOut ?? existing.CheckOut;
        var mapping = m.RoomCode is null ? null : FindMapping(channel, m);

        var roomId = existing.RoomId;
        var currentRoom = await db.Rooms.FirstAsync(r => r.Id == existing.RoomId, ct);
        var wantedType = mapping?.RoomType ?? currentRoom.Type;
        var roomStillFree = currentRoom.Type == wantedType && !await db.Reservations.AnyAsync(r =>
            r.RoomId == currentRoom.Id && r.Id != existing.Id && Reservation.BlockingStatuses.Contains(r.Status) &&
            r.CheckIn < checkOut && r.CheckOut > checkIn, ct);
        if (!roomStillFree)
        {
            var room = await inventory.FindFreeRoomAsync(wantedType, checkIn, checkOut, ct)
                ?? throw new ConflictException($"No free {wantedType} room for the new dates.");
            roomId = room.Id;
        }

        var nights = checkOut.DayNumber - checkIn.DayNumber;
        if (m.TotalAmount is decimal total and > 0 && nights > 0) existing.NegotiatedRate = decimal.Round(total / nights, 2);
        await reservations.UpdateAsync(existing.Id, new UpdateReservationRequest(
            existing.GuestId, roomId, checkIn, checkOut, Math.Max(1, m.Adults), Math.Max(0, m.Children),
            existing.MealPlan, m.Notes ?? existing.Notes, mapping?.RatePlanId ?? existing.RatePlanId,
            existing.CompanyAccountId, existing.AgencyAccountId, existing.GuaranteeType, existing.GuaranteeReference,
            OverrideRestrictions: false), ct);
    }

    private static ChannelMapping FindMapping(Channel channel, InboundReservation m) =>
        channel.Mappings.FirstOrDefault(x =>
            string.Equals(x.ExternalRoomCode, m.RoomCode, StringComparison.OrdinalIgnoreCase) &&
            (m.RateCode is null || string.Equals(x.ExternalRateCode, m.RateCode, StringComparison.OrdinalIgnoreCase)))
        ?? throw new BusinessRuleException($"No mapping for room '{m.RoomCode}' / rate '{m.RateCode}'.");

    private async Task<InboundResultDto> LogAsync(Channel channel, ChannelMessageType type, string? reference,
        string body, Guid? reservationId, string? error, CancellationToken ct)
    {
        db.ChannelMessages.Add(new ChannelMessage
        {
            TenantId = channel.TenantId, ChannelId = channel.Id, Type = type, Inbound = true,
            ExternalReference = reference, Success = error is null, Error = error,
            Payload = Redact(body), ReservationId = reservationId
        });
        await db.SaveChangesAsync(ct);
        return new InboundResultDto(error is null, false, null, reservationId, error);
    }

    /// <summary>Card-like numbers are masked before the payload is logged (PCI).</summary>
    private static string Redact(string body)
    {
        var text = body.Length > MaxPayloadLog ? body[..MaxPayloadLog] : body;
        return System.Text.RegularExpressions.Regex.Replace(text, @"(?:\d[ -]?){13,19}", "****");
    }

    private static int? Max(IEnumerable<int?> values) => values.Where(v => v.HasValue).Select(v => v!.Value).DefaultIfEmpty().Max() is var x && x > 0 ? x : null;
    private static int? Min(IEnumerable<int?> values) { var v = values.Where(x => x.HasValue).Select(x => x!.Value).ToList(); return v.Count > 0 ? v.Min() : null; }

    private async Task ValidateAsync(SaveChannelRequest r, Guid? id, CancellationToken ct)
    {
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.Channels.AnyAsync(c => c.Code == code && c.Id != id, ct))
            throw new ConflictException($"A channel with code {code} already exists.");
        var planIds = r.Mappings.Where(m => m.RatePlanId.HasValue).Select(m => m.RatePlanId!.Value).Distinct().ToList();
        if (planIds.Count > 0 && await db.RatePlans.CountAsync(p => planIds.Contains(p.Id), ct) != planIds.Count)
            throw new BusinessRuleException("Unknown rate plan in the mappings.");
        if (r.Mappings.GroupBy(m => (m.ExternalRoomCode.Trim().ToUpperInvariant(), m.ExternalRateCode.Trim().ToUpperInvariant())).Any(g => g.Count() > 1))
            throw new BusinessRuleException("Each external room/rate pair may be mapped once.");
    }

    private void Apply(Channel c, SaveChannelRequest r)
    {
        c.Code = r.Code.Trim().ToUpperInvariant();
        c.Name = r.Name.Trim();
        c.IsActive = r.IsActive;
        c.CommissionPercent = r.CommissionPercent;
        c.PushUrl = string.IsNullOrWhiteSpace(r.PushUrl) ? null : r.PushUrl.Trim();
        if (r.PushApiKey is not null) c.PushApiKey = r.PushApiKey.Length == 0 ? null : r.PushApiKey.Trim();
        foreach (var m in r.Mappings)
            c.Mappings.Add(new ChannelMapping
            {
                TenantId = tenant.TenantId, ChannelId = c.Id, RoomType = m.RoomType, RatePlanId = m.RatePlanId,
                ExternalRoomCode = m.ExternalRoomCode.Trim().ToUpperInvariant(),
                ExternalRateCode = m.ExternalRateCode.Trim().ToUpperInvariant()
            });
    }

    private async Task<ChannelDto> GetAsync(Guid id, CancellationToken ct)
    {
        var c = await LoadAsync(id, ct);
        var plans = await db.RatePlans.ToDictionaryAsync(p => p.Id, p => p.Code, ct);
        return Map(c, plans);
    }

    private async Task<Channel> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Channels.Include(c => c.Mappings).FirstOrDefaultAsync(c => c.Id == id, ct)
        ?? throw new NotFoundException(nameof(Channel), id);

    private static ChannelDto Map(Channel c, Dictionary<Guid, string> plans) => new(
        c.Id, c.Code, c.Name, c.IsActive, c.CommissionPercent, c.PushUrl, !string.IsNullOrEmpty(c.PushApiKey),
        c.Secret.Length > 6 ? c.Secret[..4] + "…" + c.Secret[^2..] : "…",
        c.LastPushAt, c.LastPushSuccess, c.LastPushError,
        c.Mappings.OrderBy(m => m.RoomType).Select(m => new ChannelMappingDto(m.Id, m.RoomType, m.RatePlanId,
            m.RatePlanId is Guid p ? plans.GetValueOrDefault(p) : null, m.ExternalRoomCode, m.ExternalRateCode)).ToList());
}
