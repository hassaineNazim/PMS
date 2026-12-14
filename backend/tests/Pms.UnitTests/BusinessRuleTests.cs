using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Pms.Application.Features.Billing;
using Pms.Application.Features.CashRegister;
using Pms.Application.Features.CheckIn;
using Pms.Application.Integrations;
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
            Status = InvoiceStatus.Pending, Nights = 2, PricePerNight = 5000, TaxRate = 0, AmountPaid = 10000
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
    public async Task CheckIn_rejects_dirty_rooms()
    {
        var act = await CheckInActionAsync(RoomStatus.Dirty);
        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("*dirty*");
    }

    [Fact]
    public async Task CheckIn_rejects_out_of_service_rooms()
    {
        var act = await CheckInActionAsync(RoomStatus.OutOfService);
        await act.Should().ThrowAsync<ConflictException>().WithMessage("*out of service*");
    }

    private async Task<Func<Task>> CheckInActionAsync(RoomStatus status)
    {
        var db = InMemoryDb.Create(_tenantId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var guest = new Guest { TenantId = _tenantId, FirstName = "Ali", LastName = "B" };
        var room = new Room { TenantId = _tenantId, Number = "201", Status = status, PricePerNight = 4000, Capacity = 2 };
        var reservation = new Reservation
        {
            TenantId = _tenantId, GuestId = guest.Id, RoomId = room.Id,
            CheckIn = today, CheckOut = today.AddDays(2),
            Status = ReservationStatus.Confirmed, Adults = 1, TotalAmount = 8000
        };
        db.Tenants.Add(new Tenant { Id = _tenantId, Name = "Hotel", Slug = "hotel", Currency = "DZD" });
        db.Guests.Add(guest);
        db.Rooms.Add(room);
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync();

        var tenant = new TestTenant(_tenantId);
        var service = new CheckInService(db, tenant, new UnusedDisplay(), new FolioService(db, tenant),
            NullLogger<CheckInService>.Instance);
        return () => service.CheckInAsync(reservation.Id, new CheckInRequest(null));
    }

    [Fact]
    public void OpenCashSessionValidator_rejects_negative_opening_float()
    {
        var validator = new OpenCashSessionValidator();
        validator.Validate(new OpenCashSessionRequest(-100)).IsValid.Should().BeFalse();
        validator.Validate(new OpenCashSessionRequest(5000)).IsValid.Should().BeTrue();
    }

    private sealed class UnusedDisplay : IDisplayProvider
    {
        public string Name => "unused";
        public Task<DisplayResult> ShowWelcomeAsync(GuestDisplayInfo guest, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<DisplayResult> ClearAsync(string roomNumber, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
