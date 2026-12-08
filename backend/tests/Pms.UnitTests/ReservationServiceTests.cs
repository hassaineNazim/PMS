using FluentAssertions;
using Pms.Application.Features.Billing;
using Pms.Application.Features.Pricing;
using Pms.Infrastructure.Persistence;
using Pms.Application.Features.Reservations;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;
using Xunit;

namespace Pms.UnitTests;

public class ReservationServiceTests
{
    private readonly Guid _tenant = Guid.NewGuid();

    private async Task<(ReservationService svc, Guid guestId, Guid roomId)> SeedAsync()
    {
        var db = InMemoryDb.Create(_tenant);
        db.Tenants.Add(new Tenant { Id = _tenant, Name = "T", Slug = "t", Currency = "DZD", DefaultTaxRate = 9m });
        var guest = new Guest { TenantId = _tenant, FirstName = "Test", LastName = "Guest" };
        var room = new Room { TenantId = _tenant, Number = "101", PricePerNight = 100m, Capacity = 2 };
        db.Guests.Add(guest);
        db.Rooms.Add(room);
        await db.SaveChangesAsync();
        return (Svc(db), guest.Id, room.Id);
    }

    private ReservationService Svc(AppDbContext db) =>
        new(db, new TestTenant(_tenant), new PricingService(db), new FolioService(db, new TestTenant(_tenant)));

    private static UpdateReservationRequest Upd(ReservationDto r, Guid roomId, MealPlan? plan = null, string? checkOut = null) =>
        new(r.GuestId, roomId, r.CheckIn, checkOut is null ? r.CheckOut : DateOnly.Parse(checkOut),
            r.Adults, r.Children, plan ?? r.MealPlan, r.Notes);

    /// <summary>Seeds two rooms and an in-house (checked-in) stay with its invoice.</summary>
    private async Task<(AppDbContext db, ReservationService svc, ReservationDto res, Room r1, Room r2)> SeedInHouseAsync()
    {
        var db = InMemoryDb.Create(_tenant);
        db.Tenants.Add(new Tenant { Id = _tenant, Name = "T", Slug = "t", Currency = "DZD", DefaultTaxRate = 0m, HalfBoardSupplement = 1000m });
        var guest = new Guest { TenantId = _tenant, FirstName = "A", LastName = "B" };
        var r1 = new Room { TenantId = _tenant, Number = "101", PricePerNight = 100m, Capacity = 2 };
        var r2 = new Room { TenantId = _tenant, Number = "102", PricePerNight = 200m, Capacity = 2 };
        db.Guests.Add(guest); db.Rooms.AddRange(r1, r2);
        await db.SaveChangesAsync();

        var svc = Svc(db);
        var res = await svc.CreateAsync(Req(guest.Id, r1.Id, "2026-06-10", "2026-06-12", MealPlan.HalfBoard));

        // Simulate the check-in: reservation in house, room occupied, invoice issued.
        var entity = db.Reservations.Single(x => x.Id == res.Id);
        entity.Status = ReservationStatus.CheckedIn;
        r1.Status = RoomStatus.Occupied;
        var invoice = new Invoice
        {
            TenantId = _tenant, Number = "INV-2026-00001", ReservationId = res.Id, GuestId = guest.Id,
            RoomId = r1.Id, CheckIn = entity.CheckIn, CheckOut = entity.CheckOut, Nights = entity.Nights,
            PricePerNight = r1.PricePerNight, RoomSubtotal = entity.TotalAmount, MealPlanSubtotal = entity.MealPlanTotal
        };
        invoice.Recalculate();
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();
        return (db, svc, await svc.GetByIdAsync(res.Id), r1, r2);
    }

    [Fact]
    public async Task Moving_an_in_house_guest_frees_old_room_and_occupies_new_one()
    {
        var (db, svc, res, r1, r2) = await SeedInHouseAsync();

        await svc.UpdateAsync(res.Id, Upd(res, r2.Id));

        db.Rooms.Single(r => r.Id == r1.Id).Status.Should().Be(RoomStatus.Dirty);
        db.Rooms.Single(r => r.Id == r2.Id).Status.Should().Be(RoomStatus.Occupied);
    }

    [Fact]
    public async Task Moving_an_in_house_guest_to_an_occupied_room_is_rejected()
    {
        var (db, svc, res, _, r2) = await SeedInHouseAsync();
        r2.Status = RoomStatus.Occupied;
        await db.SaveChangesAsync();

        var act = async () => await svc.UpdateAsync(res.Id, Upd(res, r2.Id));
        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Editing_an_in_house_stay_resyncs_the_invoice()
    {
        var (db, svc, res, _, r2) = await SeedInHouseAsync();

        // Move to the 200/night room and extend to 3 nights.
        await svc.UpdateAsync(res.Id, Upd(res, r2.Id, checkOut: "2026-06-13"));

        var invoice = db.Invoices.Single(i => i.ReservationId == res.Id);
        invoice.RoomId.Should().Be(r2.Id);
        invoice.Nights.Should().Be(3);
        invoice.RoomSubtotal.Should().Be(600m);
        invoice.MealPlanSubtotal.Should().Be(3000m); // 3 nights × 1 pers × 1000
        invoice.Total.Should().Be(3600m);
    }

    [Fact]
    public async Task Meal_supplement_snapshot_is_kept_when_board_type_is_unchanged()
    {
        var (db, svc, res, r1, _) = await SeedInHouseAsync();
        db.Tenants.Single().HalfBoardSupplement = 5000m; // price list changed since booking
        await db.SaveChangesAsync();

        var updated = await svc.UpdateAsync(res.Id, Upd(res, r1.Id, checkOut: "2026-06-13"));

        updated.MealPlanTotal.Should().Be(3000m); // still 1000/night, not 5000
    }

    private static CreateReservationRequest Req(Guid g, Guid r, string ci, string co,
        MealPlan plan = MealPlan.RoomOnly, int adults = 1) =>
        new(g, r, DateOnly.Parse(ci), DateOnly.Parse(co), adults, 0, plan, null, null);

    [Fact]
    public async Task Creating_a_reservation_computes_total_from_nights()
    {
        var (svc, g, r) = await SeedAsync();
        var dto = await svc.CreateAsync(Req(g, r, "2026-06-10", "2026-06-13", adults: 2));

        dto.Nights.Should().Be(3);
        dto.RoomTotal.Should().Be(300m);
        dto.Status.Should().Be(ReservationStatus.Confirmed);
    }

    [Fact]
    public async Task Meal_plan_adds_supplement_per_person_per_night()
    {
        var db = InMemoryDb.Create(_tenant);
        db.Tenants.Add(new Tenant { Id = _tenant, Name = "T", Slug = "t", Currency = "DZD", HalfBoardSupplement = 2000m });
        var guest = new Guest { TenantId = _tenant, FirstName = "A", LastName = "B" };
        var room = new Room { TenantId = _tenant, Number = "101", PricePerNight = 100m, Capacity = 4 };
        db.Guests.Add(guest); db.Rooms.Add(room);
        await db.SaveChangesAsync();
        var svc = Svc(db);

        // 3 nights × 2 persons × 2000 = 12000 meal plan
        var dto = await svc.CreateAsync(Req(guest.Id, room.Id, "2026-06-10", "2026-06-13", MealPlan.HalfBoard, adults: 2));

        dto.MealPlanTotal.Should().Be(12000m);
        dto.TotalAmount.Should().Be(300m + 12000m);
    }

    [Fact]
    public async Task Overlapping_reservation_for_same_room_is_rejected()
    {
        var (svc, g, r) = await SeedAsync();
        await svc.CreateAsync(Req(g, r, "2026-06-10", "2026-06-15"));
        var act = async () => await svc.CreateAsync(Req(g, r, "2026-06-12", "2026-06-18"));
        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Adjacent_reservations_are_allowed()
    {
        var (svc, g, r) = await SeedAsync();
        await svc.CreateAsync(Req(g, r, "2026-06-10", "2026-06-12"));
        var second = await svc.CreateAsync(Req(g, r, "2026-06-12", "2026-06-14"));
        second.Should().NotBeNull();
    }

    [Fact]
    public async Task Availability_excludes_booked_room()
    {
        var (svc, g, r) = await SeedAsync();
        await svc.CreateAsync(Req(g, r, "2026-06-10", "2026-06-15"));
        var available = await svc.GetAvailableRoomsAsync(
            new AvailabilityRequest(new DateOnly(2026, 6, 11), new DateOnly(2026, 6, 13), null));
        available.Should().BeEmpty();
    }

    [Fact]
    public async Task Cancelled_reservation_frees_the_dates()
    {
        var (svc, g, r) = await SeedAsync();
        var first = await svc.CreateAsync(Req(g, r, "2026-06-10", "2026-06-15"));
        await svc.CancelAsync(first.Id);
        var second = await svc.CreateAsync(Req(g, r, "2026-06-11", "2026-06-13"));
        second.Should().NotBeNull();
    }
}
