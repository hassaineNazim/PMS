using FluentAssertions;
using Pms.Application.Features.Auth;
using Pms.Application.Features.Billing;
using Pms.Application.Features.CashRegister;
using Pms.Application.Features.CheckIn;
using Pms.Application.Features.Pricing;
using Pms.Application.Features.Reservations;
using Pms.Application.Features.Users;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;
using Xunit;

namespace Pms.UnitTests;

public class BusinessRuleTests
{
    private readonly Guid _tenantId = Guid.NewGuid();

    [Fact]
    public void Invoice_Recalculate_updates_status_symmetrically()
    {
        var invoice = new Invoice
        {
            Status = InvoiceStatus.Pending,
            Nights = 2,
            PricePerNight = 5000,
            TaxRate = 0,
            AmountPaid = 10000
        };

        invoice.Recalculate();
        invoice.Status.Should().Be(InvoiceStatus.Paid);
        invoice.BalanceDue.Should().Be(0);

        // Refund or additional charge reducing net paid below total
        invoice.AmountPaid = 5000;
        invoice.Recalculate();
        invoice.Status.Should().Be(InvoiceStatus.Pending);
        invoice.BalanceDue.Should().Be(5000);
    }

    [Fact]
    public void Invoice_Recalculate_preserves_terminal_statuses()
    {
        var invoice = new Invoice
        {
            Status = InvoiceStatus.Cancelled,
            Nights = 2,
            PricePerNight = 5000,
            TaxRate = 0,
            AmountPaid = 10000
        };

        invoice.Recalculate();
        invoice.Status.Should().Be(InvoiceStatus.Cancelled);

        invoice.Status = InvoiceStatus.Refunded;
        invoice.Recalculate();
        invoice.Status.Should().Be(InvoiceStatus.Refunded);
    }

    [Fact]
    public async Task CheckIn_rejects_dirty_or_occupied_rooms()
    {
        var db = InMemoryDb.Create(_tenantId);
        var tenant = new Tenant { Id = _tenantId, Name = "Hotel", Slug = "hotel", Currency = "DZD" };
        var guest = new Guest { TenantId = _tenantId, FirstName = "Ali", LastName = "B" };
        var dirtyRoom = new Room { TenantId = _tenantId, Number = "201", Status = RoomStatus.Dirty, PricePerNight = 4000, Capacity = 2 };
        db.Tenants.Add(tenant);
        db.Guests.Add(guest);
        db.Rooms.Add(dirtyRoom);

        var reservation = new Reservation
        {
            TenantId = _tenantId,
            GuestId = guest.Id,
            RoomId = dirtyRoom.Id,
            CheckIn = DateOnly.FromDateTime(DateTime.UtcNow),
            CheckOut = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2)),
            Status = ReservationStatus.Confirmed,
            Adults = 1,
            Nights = 2,
            TotalAmount = 8000
        };
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync();

        var testTenant = new TestTenant(_tenantId);
        var checkInService = new CheckInService(db, testTenant, new NoopTvService());

        var act = async () => await checkInService.CheckInAsync(reservation.Id, new CheckInRequest(null));
        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("*Room 201 is currently Dirty*");
    }

    [Fact]
    public async Task UserService_creates_and_soft_deletes_users()
    {
        var db = InMemoryDb.Create(_tenantId);
        var testTenant = new TestTenant(_tenantId);
        var hasher = new FakePasswordHasher();
        var userService = new UserService(db, testTenant, hasher);

        var created = await userService.CreateAsync(new CreateUserRequest(
            "staff@hotel.dz",
            "Staff Member",
            "secret123",
            UserRole.Receptionist));

        created.Should().NotBeNull();
        created.Email.Should().Be("staff@hotel.dz");
        created.IsActive.Should().BeTrue();

        // Duplicate email in same tenant rejected
        var dupAct = async () => await userService.CreateAsync(new CreateUserRequest(
            "staff@hotel.dz",
            "Staff Duplicate",
            "secret123",
            UserRole.Receptionist));
        await dupAct.Should().ThrowAsync<BusinessRuleException>();

        // Soft delete
        await userService.DeleteAsync(created.Id);
        var reloaded = await userService.GetByIdAsync(created.Id);
        reloaded.IsActive.Should().BeFalse();
    }

    [Fact]
    public void OpenCashSessionValidator_rejects_negative_opening_float()
    {
        var validator = new OpenCashSessionValidator();
        var invalid = validator.Validate(new OpenCashSessionRequest(-100));
        invalid.IsValid.Should().BeFalse();

        var valid = validator.Validate(new OpenCashSessionRequest(5000));
        valid.IsValid.Should().BeTrue();
    }

    private sealed class NoopTvService : Pms.Application.Features.TvDisplay.ITvDisplayService
    {
        public Task<bool> WelcomeGuestAsync(Guid tenantId, string roomNumber, string guestName, DateOnly checkOut, CancellationToken ct = default)
            => Task.FromResult(true);

        public Task<bool> ClearRoomAsync(Guid tenantId, string roomNumber, CancellationToken ct = default)
            => Task.FromResult(true);
    }

    private sealed class FakePasswordHasher : Pms.Application.Common.IPasswordHasher
    {
        public string Hash(string password) => $"hashed_{password}";
        public bool Verify(string password, string hash) => hash == $"hashed_{password}";
    }
}
