using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pms.Infrastructure.Persistence;
using Xunit;

namespace Pms.IntegrationTests;

/// <summary>End-to-end checks of the 5-star modules against a real PostgreSQL.</summary>
public class HotelOperationsApiTests(PmsApiFactory factory) : IClassFixture<PmsApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private record AuthResponse(string Token, UserInfo User);
    private record UserInfo(string Email, string Role, List<string> Permissions, DateOnly? BusinessDate);
    private record IdResponse(Guid Id);

    private async Task<(HttpClient Client, AuthResponse Auth)> LoginAsync(string email, string password)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password, tenantSlug = "demo" });
        login.StatusCode.Should().Be(HttpStatusCode.OK, await login.Content.ReadAsStringAsync());
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return (client, auth);
    }

    [Fact]
    public async Task Permissions_are_enforced_per_role_and_logins_are_audited()
    {
        var (admin, adminAuth) = await LoginAsync("admin@demo.com", "admin123");
        adminAuth.User.Permissions.Should().Contain("users.manage");

        var created = await admin.PostAsJsonAsync("/api/admin/users", new
        {
            email = "reception@demo.com", fullName = "Réception", role = "Receptionist", password = "Reception2026"
        });
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());

        var (desk, deskAuth) = await LoginAsync("reception@demo.com", "Reception2026");
        deskAuth.User.Permissions.Should().Contain("frontdesk.checkin").And.NotContain("users.manage");

        (await desk.GetAsync("/api/reservations")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await desk.GetAsync("/api/admin/users")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await desk.PostAsJsonAsync("/api/night-audit/run", new { markNoShows = true })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await desk.GetAsync("/api/channels")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // The establishment can grant more to a role.
        var matrix = await admin.GetFromJsonAsync<JsonElement>("/api/admin/roles");
        var deskGrants = matrix.GetProperty("roles").EnumerateArray()
            .First(r => r.GetProperty("role").GetString() == "Receptionist")
            .GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!).ToList();
        var saved = await admin.PutAsJsonAsync("/api/admin/roles/Receptionist", new { permissions = deskGrants.Append("channels.manage") });
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        (await desk.GetAsync("/api/channels")).StatusCode.Should().Be(HttpStatusCode.OK);

        var audit = await admin.GetFromJsonAsync<JsonElement>("/api/admin/audit?action=login&pageSize=50");
        audit.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("userName").GetString())
            .Should().Contain("reception@demo.com");
    }

    [Fact]
    public async Task Audit_trail_cannot_be_altered_in_the_database()
    {
        await LoginAsync("admin@demo.com", "admin123"); // produces at least one audit row
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var update = () => db.Database.ExecuteSqlRawAsync("UPDATE audit_logs SET action = 'tampered'");
        (await update.Should().ThrowAsync<Npgsql.PostgresException>()).Which.MessageText.Should().Contain("append-only");
        var delete = () => db.Database.ExecuteSqlRawAsync("DELETE FROM audit_logs");
        await delete.Should().ThrowAsync<Npgsql.PostgresException>();
    }

    [Fact]
    public async Task Public_booking_engine_sells_public_plans_and_creates_a_web_booking()
    {
        var anonymous = factory.CreateClient();
        var hotel = await anonymous.GetFromJsonAsync<JsonElement>("/api/public/hotels/demo");
        var today = DateOnly.Parse(hotel.GetProperty("today").GetString()!);
        var checkIn = today.AddDays(40);
        var checkOut = checkIn.AddDays(3);

        var search = await anonymous.GetFromJsonAsync<JsonElement>(
            $"/api/public/hotels/demo/availability?checkIn={checkIn:yyyy-MM-dd}&checkOut={checkOut:yyyy-MM-dd}&adults=2");
        var doubles = search.GetProperty("roomTypes").EnumerateArray().First(t => t.GetProperty("roomType").GetString() == "Double");
        var offers = doubles.GetProperty("offers").EnumerateArray().ToList();
        offers.Select(o => o.GetProperty("ratePlanCode").GetString()).Should().Contain("BAR").And.NotContain("CORP-EX");
        var bar = offers.First(o => o.GetProperty("ratePlanCode").GetString() == "BAR");

        var booking = await anonymous.PostAsJsonAsync("/api/public/hotels/demo/bookings", new
        {
            checkIn = checkIn.ToString("yyyy-MM-dd"), checkOut = checkOut.ToString("yyyy-MM-dd"), roomType = "Double",
            ratePlanId = bar.GetProperty("ratePlanId").GetGuid(), adults = 2, children = 0,
            firstName = "Amina", lastName = "Web", email = "amina.web@example.com", language = "ar", acceptConditions = true
        });
        booking.StatusCode.Should().Be(HttpStatusCode.OK, await booking.Content.ReadAsStringAsync());
        var confirmation = await booking.Content.ReadFromJsonAsync<JsonElement>();
        var code = confirmation.GetProperty("confirmationCode").GetString();
        code.Should().NotBeNullOrEmpty();
        confirmation.GetProperty("total").GetDecimal().Should().Be(bar.GetProperty("total").GetDecimal());

        var (admin, _) = await LoginAsync("admin@demo.com", "admin123");
        var list = await admin.GetFromJsonAsync<JsonElement>($"/api/reservations?from={checkIn:yyyy-MM-dd}&to={checkOut:yyyy-MM-dd}");
        var made = list.EnumerateArray().Single(r => r.GetProperty("confirmationCode").GetString() == code);
        made.GetProperty("source").GetString().Should().Be("Web");
        made.GetProperty("ratePlanName").GetString().Should().Be("Tarif public flexible");

        // A card number in the free text is refused (never stored).
        var withCard = await anonymous.PostAsJsonAsync("/api/public/hotels/demo/bookings", new
        {
            checkIn = checkIn.ToString("yyyy-MM-dd"), checkOut = checkOut.ToString("yyyy-MM-dd"), roomType = "Double",
            ratePlanId = bar.GetProperty("ratePlanId").GetGuid(), adults = 1, children = 0, firstName = "X", lastName = "Y",
            email = "x@example.com", notes = "ma carte 4111 1111 1111 1111", acceptConditions = true
        });
        withCard.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await anonymous.GetAsync("/api/public/hotels/unknown-hotel")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Channel_webhook_requires_a_valid_signature_and_is_idempotent()
    {
        var (admin, auth) = await LoginAsync("admin@demo.com", "admin123");
        var channels = await admin.GetFromJsonAsync<List<IdResponse>>("/api/channels");
        var channelId = channels!.Single().Id;
        var secret = (await (await admin.PostAsync($"/api/channels/{channelId}/secret", null))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("secret").GetString()!;

        var arrival = auth.User.BusinessDate!.Value.AddDays(60);
        var body = JsonSerializer.Serialize(new
        {
            type = "new", reference = "OTA-77881", roomCode = "STE", rateCode = "BAR",
            checkIn = arrival.ToString("yyyy-MM-dd"), checkOut = arrival.AddDays(2).ToString("yyyy-MM-dd"),
            adults = 2, children = 1, totalAmount = 50000m,
            guest = new { firstName = "Hans", lastName = "Müller", email = "hans@example.com", language = "en" }
        });

        HttpRequestMessage Signed(string payload, string? signature = null)
        {
            var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            var mac = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{ts}.{payload}"))).ToLowerInvariant();
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/public/channels/demo/OTA/reservations")
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            request.Headers.Add("X-Pms-Timestamp", ts);
            request.Headers.Add("X-Pms-Signature", signature ?? mac);
            return request;
        }

        var anonymous = factory.CreateClient();
        (await anonymous.SendAsync(Signed(body, "deadbeef"))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var first = await anonymous.SendAsync(Signed(body));
        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        var result = await first.Content.ReadFromJsonAsync<JsonElement>();
        result.GetProperty("duplicate").GetBoolean().Should().BeFalse();

        var retry = await (await anonymous.SendAsync(Signed(body))).Content.ReadFromJsonAsync<JsonElement>();
        retry.GetProperty("duplicate").GetBoolean().Should().BeTrue();
        retry.GetProperty("reservationId").GetGuid().Should().Be(result.GetProperty("reservationId").GetGuid());

        var reservation = await admin.GetFromJsonAsync<JsonElement>($"/api/reservations/{result.GetProperty("reservationId").GetGuid()}");
        reservation.GetProperty("channelName").GetString().Should().Be("OTA Démo");
        reservation.GetProperty("roomType").GetString().Should().Be("Suite");
        reservation.GetProperty("totalAmount").GetDecimal().Should().Be(50000m);
    }

    [Fact]
    public async Task Night_audit_precheck_and_rate_plans_are_available()
    {
        var (admin, _) = await LoginAsync("admin@demo.com", "admin123");
        var precheck = await admin.GetAsync("/api/night-audit/precheck");
        precheck.StatusCode.Should().Be(HttpStatusCode.OK);
        var plans = await admin.GetFromJsonAsync<JsonElement>("/api/rate-plans");
        plans.EnumerateArray().Select(p => p.GetProperty("code").GetString()).Should().Contain(["BAR", "NRF", "BB", "CORP-EX"]);

        var aging = await admin.GetAsync("/api/accounts/aging");
        aging.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
