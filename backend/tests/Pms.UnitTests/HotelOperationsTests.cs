using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Features.Billing;
using Pms.Application.Features.Channels;
using Pms.Application.Features.Inventory;
using Pms.Application.Features.NightAudit;
using Pms.Application.Features.Pricing;
using Pms.Application.Features.Reservations;
using Pms.Application.Security;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;
using Pms.Infrastructure.Integrations.Channels;
using Pms.Infrastructure.Persistence;
using Xunit;

namespace Pms.UnitTests;

public sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
}

public sealed class TestUser(UserRole? role) : ICurrentUser
{
    public Guid? UserId { get; } = Guid.NewGuid();
    public string? Email => "tester@hotel.test";
    public UserRole? Role { get; } = role;
    public bool IsAuthenticated => Role is not null;
}

/// <summary>Grants everything except the listed permissions.</summary>
public sealed class DenyPermissions(params string[] denied) : IPermissionService
{
    public Task<IReadOnlySet<string>> GetForRoleAsync(UserRole role, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<string>>(Permissions.All.Except(denied).ToHashSet());
    public Task<bool> CurrentUserHasAsync(string permission, CancellationToken ct = default) =>
        Task.FromResult(!denied.Contains(permission));
    public Task EnsureAsync(string permission, CancellationToken ct = default) =>
        denied.Contains(permission) ? throw new ForbiddenException(permission) : Task.CompletedTask;
}

public class PricingRulesTests
{
    [Theory]
    [InlineData(StayAmountRule.None, 0, 0)]
    [InlineData(StayAmountRule.FirstNight, 0, 100)]
    [InlineData(StayAmountRule.Percent, 25, 75)]
    [InlineData(StayAmountRule.FullStay, 0, 300)]
    public void Stay_amount_rules(StayAmountRule rule, decimal percent, decimal expected) =>
        StayAmount.Compute(rule, percent, 300m, 3).Should().Be(expected);

    [Fact]
    public void Rate_plan_adjusts_the_public_price_and_never_goes_negative()
    {
        new RatePlan { PriceAdjustmentPercent = -10m }.ApplyTo(100m).Should().Be(90m);
        new RatePlan { PriceAdjustmentPercent = 8m, PriceAdjustmentAmount = 2m }.ApplyTo(100m).Should().Be(110m);
        new RatePlan { PriceAdjustmentAmount = -500m }.ApplyTo(100m).Should().Be(0m);
    }

    private static readonly DateOnly Today = new(2026, 6, 1);

    [Fact]
    public void Plan_length_and_advance_conditions_are_checked()
    {
        var plan = new RatePlan { Code = "BB", MinNights = 2, MaxNights = 5, MinAdvanceDays = 7 };
        var codes = BookingRules.Check(plan, RoomType.Double, Today.AddDays(3), Today.AddDays(4), Today, [])
            .Select(v => v.Code);
        codes.Should().BeEquivalentTo(["min_stay", "min_advance"]);
        BookingRules.Check(plan, RoomType.Double, Today.AddDays(10), Today.AddDays(13), Today, []).Should().BeEmpty();
    }

    [Fact]
    public void Date_restrictions_apply_to_their_room_type_and_plan_only()
    {
        var plan = new RatePlan { Code = "BAR" };
        var other = Guid.NewGuid();
        var restrictions = new List<RateRestriction>
        {
            new() { Date = Today.AddDays(2), StopSell = true, RoomType = RoomType.Suite },          // other type
            new() { Date = Today.AddDays(2), ClosedToArrival = true, RatePlanId = other },          // other plan
            new() { Date = Today.AddDays(2), MinStay = 3 },                                          // everything
            new() { Date = Today.AddDays(4), ClosedToDeparture = true, RoomType = RoomType.Double }
        };
        BookingRules.Check(plan, RoomType.Double, Today.AddDays(2), Today.AddDays(4), Today, restrictions)
            .Select(v => v.Code).Should().BeEquivalentTo(["min_stay", "closed_to_departure"]);

        BookingRules.Check(plan, RoomType.Suite, Today.AddDays(1), Today.AddDays(3), Today, restrictions)
            .Select(v => v.Code).Should().Contain("stop_sell");
    }
}

public class HotelOperationsTests
{
    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 6, 1, 9, 0, 0, TimeSpan.Zero));
    private static readonly DateOnly Day = new(2026, 6, 1);

    private sealed record Ctx(AppDbContext Db, ReservationService Reservations, FolioService Folio, Guid GuestId,
        Room Single, Room Double1, Room Double2);

    private async Task<Ctx> SeedAsync(IPermissionService? permissions = null)
    {
        var db = InMemoryDb.Create(_tenantId);
        db.Tenants.Add(new Tenant
        {
            Id = _tenantId, Name = "Hôtel Test", Slug = "test", Currency = "DZD", DefaultTaxRate = 0m,
            BusinessDate = Day, CheckInTime = new TimeOnly(14, 0), TimeZoneId = "Africa/Algiers",
            License = new License { TenantId = _tenantId, Key = "K", ValidUntil = DateTimeOffset.UtcNow.AddYears(1) }
        });
        var guest = new Guest { TenantId = _tenantId, FirstName = "Ali", LastName = "Test" };
        var single = new Room { TenantId = _tenantId, Number = "101", Type = RoomType.Single, PricePerNight = 100m, Capacity = 1 };
        var d1 = new Room { TenantId = _tenantId, Number = "201", Type = RoomType.Double, PricePerNight = 200m, Capacity = 2 };
        var d2 = new Room { TenantId = _tenantId, Number = "202", Type = RoomType.Double, PricePerNight = 220m, Capacity = 2 };
        db.Guests.Add(guest);
        db.Rooms.AddRange(single, d1, d2);
        await db.SaveChangesAsync();

        var tenant = new TestTenant(_tenantId);
        var folio = new FolioService(db, tenant);
        var svc = new ReservationService(db, tenant, new PricingService(db), folio, new InventoryService(db), permissions, _clock);
        return new Ctx(db, svc, folio, guest.Id, single, d1, d2);
    }

    private static CreateReservationRequest Req(Guid guest, Guid room, DateOnly ci, int nights, Guid? plan = null,
        GuaranteeType guarantee = GuaranteeType.None, Guid? group = null) =>
        new(guest, room, ci, ci.AddDays(nights), 1, 0, MealPlan.RoomOnly, null, "Direct", plan,
            GuaranteeType: guarantee, GroupBlockId: group);

    private async Task<RatePlan> AddPlanAsync(AppDbContext db, Action<RatePlan> setup)
    {
        var plan = new RatePlan { TenantId = _tenantId, Code = "P" + Guid.NewGuid().ToString("N")[..4], Name = "Plan" };
        setup(plan);
        db.RatePlans.Add(plan);
        await db.SaveChangesAsync();
        return plan;
    }

    [Fact]
    public async Task Booking_applies_the_rate_plan_price_conditions_and_deposit()
    {
        var c = await SeedAsync();
        var nrf = await AddPlanAsync(c.Db, p =>
        {
            p.Kind = RatePlanKind.NonRefundable; p.PriceAdjustmentPercent = -10m;
            p.CancellationPenalty = StayAmountRule.FullStay; p.DepositRule = StayAmountRule.FullStay; p.DepositDueDays = 0;
        });

        var res = await c.Reservations.CreateAsync(Req(c.GuestId, c.Double1.Id, Day.AddDays(10), 2, nrf.Id));

        res.TotalAmount.Should().Be(360m);              // 2 × 200 − 10 %
        res.NonRefundable.Should().BeTrue();
        res.DepositRequired.Should().Be(360m);
        res.DepositDueDate.Should().Be(Day);
        res.ConfirmationCode.Should().NotBeNullOrEmpty();
        (await c.Db.Folios.CountAsync(f => f.ReservationId == res.Id && f.Number == 1)).Should().Be(1);
    }

    [Fact]
    public async Task Restrictions_block_a_booking_unless_overridden_with_the_permission()
    {
        var c = await SeedAsync(new DenyPermissions(Permissions.RatesOverride));
        c.Db.RateRestrictions.Add(new RateRestriction { TenantId = _tenantId, Date = Day.AddDays(5), StopSell = true });
        await c.Db.SaveChangesAsync();

        var request = Req(c.GuestId, c.Double1.Id, Day.AddDays(4), 3) with { OverrideRestrictions = true };
        var act = () => c.Reservations.CreateAsync(request);
        (await act.Should().ThrowAsync<BusinessRuleException>()).WithMessage("*closed*not allowed to override*");
    }

    [Fact]
    public async Task Free_cancellation_before_the_deadline_then_first_night_after_it()
    {
        var c = await SeedAsync();
        var bar = await AddPlanAsync(c.Db, p => { p.CancellationDeadlineHours = 24; p.CancellationPenalty = StayAmountRule.FirstNight; });
        // Arrival 2026-06-03 14:00 local: free until 2026-06-02 14:00 local (13:00 UTC).
        var res = await c.Reservations.CreateAsync(Req(c.GuestId, c.Double1.Id, Day.AddDays(2), 3, bar.Id));

        var quote = await c.Reservations.GetCancellationQuoteAsync(res.Id);
        quote.Fee.Should().Be(0m);
        quote.WithinFreePeriod.Should().BeTrue();

        _clock.Now = new DateTimeOffset(2026, 6, 2, 15, 0, 0, TimeSpan.Zero);
        quote = await c.Reservations.GetCancellationQuoteAsync(res.Id);
        quote.Fee.Should().Be(200m);

        var cancelled = await c.Reservations.CancelAsync(res.Id, new CancelReservationRequest("Client empêché"));
        cancelled.Status.Should().Be(ReservationStatus.Cancelled);
        cancelled.CancellationFee.Should().Be(200m);

        var charge = await c.Db.Charges.SingleAsync(x => x.ReservationId == res.Id);
        charge.Category.Should().Be(ChargeCategory.CancellationFee);
        charge.BusinessDate.Should().Be(Day);

        // The invoice bills the fee only, not the cancelled nights.
        var invoice = await c.Db.Invoices.SingleAsync(i => i.ReservationId == res.Id);
        invoice.Total.Should().Be(200m);
        invoice.BalanceDue.Should().Be(200m);
        invoice.Status.Should().Be(InvoiceStatus.Pending);
    }

    [Fact]
    public async Task Free_cancellation_cancels_the_empty_invoice_but_keeps_its_number()
    {
        var c = await SeedAsync();
        var bar = await AddPlanAsync(c.Db, p => { p.CancellationDeadlineHours = 24; p.CancellationPenalty = StayAmountRule.FirstNight; });
        var res = await c.Reservations.CreateAsync(Req(c.GuestId, c.Double1.Id, Day.AddDays(10), 2, bar.Id));
        await c.Folio.IssueInvoicesAsync(res.Id);
        var number = (await c.Db.Invoices.SingleAsync(i => i.ReservationId == res.Id)).Number;

        (await c.Reservations.CancelAsync(res.Id, new CancelReservationRequest(null))).CancellationFee.Should().Be(0m);

        var invoice = await c.Db.Invoices.SingleAsync(i => i.ReservationId == res.Id);
        invoice.Total.Should().Be(0m);
        invoice.Status.Should().Be(InvoiceStatus.Cancelled);
        invoice.Number.Should().Be(number);
    }

    [Fact]
    public async Task Waiving_a_fee_requires_the_permission()
    {
        var c = await SeedAsync(new DenyPermissions(Permissions.ReservationsWaiveFees));
        var nrf = await AddPlanAsync(c.Db, p => { p.Kind = RatePlanKind.NonRefundable; p.CancellationPenalty = StayAmountRule.FullStay; });
        var res = await c.Reservations.CreateAsync(Req(c.GuestId, c.Single.Id, Day.AddDays(20), 2, nrf.Id));

        var act = () => c.Reservations.CancelAsync(res.Id, new CancelReservationRequest(null, WaiveFee: true));
        await act.Should().ThrowAsync<ForbiddenException>();
        (await c.Reservations.GetByIdAsync(res.Id)).Status.Should().Be(ReservationStatus.Confirmed);
    }

    [Fact]
    public async Task No_show_fee_only_on_a_guaranteed_booking()
    {
        var c = await SeedAsync();
        var bar = await AddPlanAsync(c.Db, p => p.NoShowPenalty = StayAmountRule.FirstNight);
        var guaranteed = await c.Reservations.CreateAsync(Req(c.GuestId, c.Double1.Id, Day, 2, bar.Id, GuaranteeType.CreditCard));
        var notGuaranteed = await c.Reservations.CreateAsync(Req(c.GuestId, c.Double2.Id, Day, 2, bar.Id));

        (await c.Reservations.MarkNoShowAsync(guaranteed.Id)).CancellationFee.Should().Be(200m);
        var second = await c.Reservations.MarkNoShowAsync(notGuaranteed.Id);
        second.CancellationFee.Should().Be(0m);
        second.Status.Should().Be(ReservationStatus.NoShow);
    }

    [Fact]
    public async Task Group_block_holds_rooms_for_the_group_only()
    {
        var c = await SeedAsync();
        var group = new GroupBlock
        {
            TenantId = _tenantId, Code = "CONF", Name = "Congrès", ArrivalDate = Day.AddDays(10),
            DepartureDate = Day.AddDays(12), CutoffDate = Day.AddDays(5)
        };
        group.Lines.Add(new GroupBlockLine { TenantId = _tenantId, GroupBlockId = group.Id, RoomType = RoomType.Double, Rooms = 2, RatePerNight = 150m });
        c.Db.GroupBlocks.Add(group);
        await c.Db.SaveChangesAsync();

        // Both doubles are held: a regular booking is refused…
        var regular = () => c.Reservations.CreateAsync(Req(c.GuestId, c.Double1.Id, Day.AddDays(10), 2));
        (await regular.Should().ThrowAsync<ConflictException>()).WithMessage("*held for groups*");

        // …while the group itself picks up its rooms.
        var res = await c.Reservations.CreateAsync(Req(c.GuestId, c.Double1.Id, Day.AddDays(10), 2, group: group.Id));
        res.GroupBlockId.Should().Be(group.Id);

        var cells = await new InventoryService(c.Db).GetAsync(Day.AddDays(10), Day.AddDays(11));
        var cell = cells.Single(x => x.RoomType == RoomType.Double);
        (cell.Sold, cell.Held, cell.Available).Should().Be((1, 1, 0));

        // Once released, the remaining room goes back on sale.
        group.ReleasedAt = DateTimeOffset.UtcNow;
        await c.Db.SaveChangesAsync();
        await c.Reservations.CreateAsync(Req(c.GuestId, c.Double2.Id, Day.AddDays(10), 2));
    }

    [Fact]
    public async Task Stay_routed_to_a_company_folio_leaves_extras_on_the_guest_folio()
    {
        var c = await SeedAsync();
        var company = new CompanyAccount { TenantId = _tenantId, Code = "ACME", Name = "Acme", AllowDirectBilling = true };
        c.Db.CompanyAccounts.Add(company);
        await c.Db.SaveChangesAsync();
        var res = await c.Reservations.CreateAsync(Req(c.GuestId, c.Double1.Id, Day, 2));

        var bill = await c.Folio.CreateFolioAsync(res.Id, new CreateFolioRequest("Acme", FolioPayer.Account, company.Id, CarriesStay: true));
        var companyFolio = bill.Folios.Single(f => f.Number == 2);
        companyFolio.CarriesStay.Should().BeTrue();

        var charge = new Charge { TenantId = _tenantId, ReservationId = res.Id, FolioId = bill.Folios.Single(f => f.Number == 1).Id,
            Category = ChargeCategory.MiniBar, Label = "Eau", Quantity = 2, UnitPrice = 50m, BusinessDate = Day };
        charge.Recalculate();
        c.Db.Charges.Add(charge);
        await c.Db.SaveChangesAsync();

        bill = await c.Folio.GetAsync(res.Id);
        bill.Folios.Single(f => f.Number == 1).Total.Should().Be(100m);
        bill.Folios.Single(f => f.Number == 2).Total.Should().Be(400m);
        bill.Total.Should().Be(500m);

        var transferred = await c.Folio.TransferToAccountAsync(companyFolio.Id);
        transferred.Folios.Single(f => f.Number == 2).TransferredToAccountAt.Should().NotBeNull();
        var invoice = await c.Db.Invoices.SingleAsync(i => i.FolioId == companyFolio.Id);
        invoice.CompanyAccountId.Should().Be(company.Id);
        invoice.DueDate.Should().Be(Day.AddDays(company.PaymentTermsDays));
    }

    [Fact]
    public async Task Night_audit_marks_no_shows_records_the_day_and_moves_the_business_date()
    {
        var c = await SeedAsync();
        var inHouse = await c.Reservations.CreateAsync(Req(c.GuestId, c.Double1.Id, Day, 2));
        var entity = await c.Db.Reservations.SingleAsync(r => r.Id == inHouse.Id);
        entity.Status = ReservationStatus.CheckedIn;
        var pending = await c.Reservations.CreateAsync(Req(c.GuestId, c.Single.Id, Day, 1));
        await c.Db.SaveChangesAsync();

        _clock.Now = new DateTimeOffset(2026, 6, 2, 1, 0, 0, TimeSpan.Zero); // past midnight locally
        var audit = new NightAuditService(c.Db, new TestTenant(_tenantId), new TestUser(UserRole.NightAuditor), c.Reservations, _clock);

        var precheck = await audit.PrecheckAsync();
        precheck.PendingArrivals.Should().ContainSingle(p => p.ReservationId == pending.Id);

        var result = await audit.RunAsync(new RunNightAuditRequest());
        result.BusinessDate.Should().Be(Day);
        result.RoomsOccupied.Should().Be(1);
        result.RoomRevenue.Should().Be(200m);
        result.NoShows.Should().Be(1);
        (await c.Reservations.GetByIdAsync(pending.Id)).Status.Should().Be(ReservationStatus.NoShow);
        (await c.Db.Tenants.SingleAsync()).BusinessDate.Should().Be(Day.AddDays(1));

        // The next day can't be closed before it is over.
        var again = () => audit.RunAsync(new RunNightAuditRequest());
        (await again.Should().ThrowAsync<BusinessRuleException>()).WithMessage("*not over*");
    }

    [Fact]
    public async Task Night_audit_refuses_to_close_with_departures_not_checked_out()
    {
        var c = await SeedAsync();
        var res = await c.Reservations.CreateAsync(Req(c.GuestId, c.Double1.Id, Day.AddDays(-2), 2));
        (await c.Db.Reservations.SingleAsync(r => r.Id == res.Id)).Status = ReservationStatus.CheckedIn;
        await c.Db.SaveChangesAsync();
        _clock.Now = new DateTimeOffset(2026, 6, 2, 1, 0, 0, TimeSpan.Zero);

        var audit = new NightAuditService(c.Db, new TestTenant(_tenantId), new TestUser(UserRole.NightAuditor), c.Reservations, _clock);
        var act = () => audit.RunAsync(new RunNightAuditRequest());
        (await act.Should().ThrowAsync<BusinessRuleException>()).WithMessage("*Departures not processed*201*");
    }

    [Fact]
    public async Task Postings_of_a_closed_day_can_no_longer_be_voided()
    {
        var c = await SeedAsync();
        var res = await c.Reservations.CreateAsync(Req(c.GuestId, c.Double1.Id, Day, 2));
        var charge = new Charge { TenantId = _tenantId, ReservationId = res.Id, Category = ChargeCategory.Restaurant,
            Label = "Dîner", Quantity = 1, UnitPrice = 80m, BusinessDate = Day.AddDays(-1) };
        charge.Recalculate();
        c.Db.Charges.Add(charge);
        await c.Db.SaveChangesAsync();

        var charges = new Pms.Application.Features.Charges.ChargeService(c.Db, new TestTenant(_tenantId),
            new TestUser(UserRole.Admin), c.Folio, new DenyPermissions());
        var act = () => charges.DeleteAsync(charge.Id);
        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    // ------------------------------------------------------------ permissions

    [Fact]
    public async Task Role_permissions_default_and_can_be_customised_per_establishment()
    {
        var db = InMemoryDb.Create(_tenantId);
        var receptionist = new PermissionService(db, new TestUser(UserRole.Receptionist));
        (await receptionist.CurrentUserHasAsync(Permissions.FrontDeskCheckIn)).Should().BeTrue();
        (await receptionist.CurrentUserHasAsync(Permissions.UsersManage)).Should().BeFalse();
        (await receptionist.CurrentUserHasAsync(Permissions.ReservationsWaiveFees)).Should().BeFalse();

        db.RolePermissionSets.Add(new RolePermissionSet
        {
            TenantId = _tenantId, Role = UserRole.Receptionist, Permissions = [Permissions.ReservationsView]
        });
        await db.SaveChangesAsync();
        (await receptionist.CurrentUserHasAsync(Permissions.FrontDeskCheckIn)).Should().BeFalse();

        var admin = new PermissionService(db, new TestUser(UserRole.Admin));
        (await admin.CurrentUserHasAsync(Permissions.UsersManage)).Should().BeTrue();
        var anonymous = new PermissionService(db, new TestUser(null));
        (await anonymous.CurrentUserHasAsync(Permissions.DashboardView)).Should().BeFalse();
    }

    [Fact]
    public void Every_default_grant_is_a_known_permission()
    {
        foreach (var role in Enum.GetValues<UserRole>())
            Permissions.DefaultsFor(role).Should().BeSubsetOf(Permissions.All);
        Permissions.DefaultsFor(UserRole.Manager).Should().NotContain(Permissions.UsersManage);
    }

    // ------------------------------------------------------------ channel manager

    [Fact]
    public void Channel_signature_rejects_tampering_and_replays()
    {
        var now = DateTimeOffset.UtcNow;
        var ts = now.ToUnixTimeSeconds().ToString();
        var sig = ChannelSignature.Compute("secret", ts, "{\"a\":1}");

        ChannelSignature.Verify("secret", ts, "{\"a\":1}", sig, now).Should().BeTrue();
        ChannelSignature.Verify("secret", ts, "{\"a\":2}", sig, now).Should().BeFalse();
        ChannelSignature.Verify("other", ts, "{\"a\":1}", sig, now).Should().BeFalse();
        ChannelSignature.Verify("secret", ts, "{\"a\":1}", sig, now.AddMinutes(6)).Should().BeFalse();
        ChannelSignature.Verify("secret", "not-a-number", "{}", sig, now).Should().BeFalse();
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.20.0.5", true)]
    [InlineData("192.168.1.10", true)]
    [InlineData("169.254.169.254", true)]
    [InlineData("::1", true)]
    [InlineData("fd00::1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("2a00:1450:4007::64", false)]
    public void Push_client_refuses_internal_addresses(string ip, bool expected) =>
        HttpChannelPushClient.IsInternal(IPAddress.Parse(ip)).Should().Be(expected);

    private sealed class NoPush : IChannelPushClient
    {
        public Task<(bool Success, string? Error)> PushAsync(string url, string? apiKey, string body, string timestamp,
            string signature, CancellationToken ct = default) => Task.FromResult((true, (string?)null));
    }

    [Fact]
    public async Task Signed_channel_booking_is_created_once_then_cancelled()
    {
        var c = await SeedAsync();
        var channel = new Channel { TenantId = _tenantId, Code = "OTA", Name = "OTA", Secret = "s3cret" };
        channel.Mappings.Add(new ChannelMapping { TenantId = _tenantId, ChannelId = channel.Id, RoomType = RoomType.Double, ExternalRoomCode = "DBL", ExternalRateCode = "BAR" });
        c.Db.Channels.Add(channel);
        await c.Db.SaveChangesAsync();

        var tenant = new TestTenant(_tenantId);
        var service = new ChannelService(c.Db, tenant, new InventoryService(c.Db), new PricingService(c.Db), c.Reservations, new NoPush(), _clock);
        var ts = _clock.Now.ToUnixTimeSeconds().ToString();

        string Body(string type) => JsonSerializer.Serialize(new
        {
            type, reference = "BK-42", roomCode = "DBL", rateCode = "BAR", checkIn = "2026-06-20", checkOut = "2026-06-23",
            adults = 2, children = 0, totalAmount = 540m,
            guest = new { firstName = "Jane", lastName = "Doe", email = "jane@example.com", language = "en" }
        });

        var body = Body("new");
        var first = await service.ReceiveAsync("test", "ota", ts, ChannelSignature.Compute("s3cret", ts, body), body);
        first.Accepted.Should().BeTrue();
        first.Duplicate.Should().BeFalse();
        var res = await c.Reservations.GetByIdAsync(first.ReservationId!.Value);
        res.TotalAmount.Should().Be(540m);
        res.ExternalReference.Should().Be("BK-42");

        var retry = await service.ReceiveAsync("test", "OTA", ts, ChannelSignature.Compute("s3cret", ts, body), body);
        retry.Duplicate.Should().BeTrue();
        (await c.Db.Reservations.CountAsync()).Should().Be(1);

        var forged = () => service.ReceiveAsync("test", "OTA", ts, "bad", body);
        await forged.Should().ThrowAsync<UnauthorizedException>();

        var cancel = Body("cancel");
        (await service.ReceiveAsync("test", "OTA", ts, ChannelSignature.Compute("s3cret", ts, cancel), cancel)).Accepted.Should().BeTrue();
        (await c.Reservations.GetByIdAsync(res.Id)).Status.Should().Be(ReservationStatus.Cancelled);
        (await c.Db.ChannelMessages.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task Ari_reports_availability_rates_and_restrictions_per_mapped_product()
    {
        var c = await SeedAsync();
        var plan = await AddPlanAsync(c.Db, p => { p.PriceAdjustmentPercent = -10m; p.MinNights = 2; });
        var channel = new Channel { TenantId = _tenantId, Code = "OTA", Name = "OTA", Secret = "x" };
        channel.Mappings.Add(new ChannelMapping { TenantId = _tenantId, ChannelId = channel.Id, RoomType = RoomType.Double, RatePlanId = plan.Id, ExternalRoomCode = "DBL", ExternalRateCode = "NRF" });
        c.Db.Channels.Add(channel);
        c.Db.RateRestrictions.Add(new RateRestriction { TenantId = _tenantId, Date = Day.AddDays(1), ClosedToArrival = true });
        await c.Db.SaveChangesAsync();
        await c.Reservations.CreateAsync(Req(c.GuestId, c.Double1.Id, Day, 1));

        var service = new ChannelService(c.Db, new TestTenant(_tenantId), new InventoryService(c.Db), new PricingService(c.Db), c.Reservations, new NoPush(), _clock);
        var ari = await service.BuildAriAsync(channel.Id, Day, Day.AddDays(2));

        var days = ari.Products.Single().Days;
        days[0].Available.Should().Be(1);
        days[0].Rate.Should().Be(180m); // cheapest double 200 − 10 %
        days[0].MinStay.Should().Be(2);
        days[1].Available.Should().Be(2);
        days[1].ClosedToArrival.Should().BeTrue();
    }
}
