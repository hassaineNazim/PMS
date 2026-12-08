using FluentAssertions;
using Pms.Application.Features.Billing;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Xunit;

namespace Pms.UnitTests;

public class FiscalAndFolioTests
{
    [Theory]
    [InlineData(1000, 10)]    // 10 slices × 1 DA = 10
    [InlineData(1050, 11)]    // 11 started slices × 1 DA = 11
    [InlineData(100, 5)]      // 1 slice = 1 DA -> below minimum 5
    [InlineData(0, 0)]        // nothing due on 0
    public void Fiscal_stamp_follows_algerian_rounding(decimal cash, decimal expected)
    {
        var tenant = new Tenant { FiscalStampEnabled = true, FiscalStampRate = 1m, FiscalStampMinimum = 5m };
        tenant.ComputeFiscalStamp(cash).Should().Be(expected);
    }

    [Fact]
    public void Disabled_stamp_returns_zero()
    {
        var tenant = new Tenant { FiscalStampEnabled = false };
        tenant.ComputeFiscalStamp(100000).Should().Be(0);
    }

    [Fact]
    public void Folio_sums_room_meal_extras_tax_stamp_minus_payments()
    {
        var tenant = new Tenant { DefaultTaxRate = 10m };
        var res = new Reservation
        {
            CheckIn = new DateOnly(2026, 6, 1),
            CheckOut = new DateOnly(2026, 6, 3), // 2 nights
            Adults = 2,
            MealPlanSupplement = 1000m, // 2 nights × 2 pers × 1000 = 4000
            TotalAmount = 20000m        // room
        };
        var charges = new List<Charge> { new() { Total = 1000m } };
        var payments = new List<Payment>
        {
            new() { Amount = 5000m, Type = PaymentType.Deposit, StampDuty = 50m }
        };

        var f = FolioService.Compute(res, tenant, charges, payments);

        f.Room.Should().Be(20000m);
        f.Meal.Should().Be(4000m);
        f.Extras.Should().Be(1000m);
        f.Subtotal.Should().Be(25000m);
        f.Tax.Should().Be(2500m);       // 10%
        f.Stamp.Should().Be(50m);
        f.Total.Should().Be(27550m);    // 25000 + 2500 + 50
        f.Paid.Should().Be(5050m);      // deposit + stamp collected on top of it
        f.Balance.Should().Be(22500m);
    }

    [Fact]
    public void Paying_the_exact_balance_in_cash_settles_the_folio()
    {
        var tenant = new Tenant { DefaultTaxRate = 9m, FiscalStampEnabled = true, FiscalStampRate = 1m, FiscalStampMinimum = 5m };
        var res = new Reservation
        {
            CheckIn = new DateOnly(2026, 12, 20),
            CheckOut = new DateOnly(2026, 12, 22),
            TotalAmount = 17800m
        };
        var payments = new List<Payment>();

        var before = FolioService.Compute(res, tenant, [], payments);
        before.Balance.Should().Be(19402m);

        // Receptionist cashes the balance shown: the stamp is collected in addition.
        payments.Add(new Payment
        {
            Amount = before.Balance,
            Method = PaymentMethod.Cash,
            Type = PaymentType.Balance,
            StampDuty = tenant.ComputeFiscalStamp(before.Balance)
        });

        var after = FolioService.Compute(res, tenant, [], payments);
        after.Stamp.Should().Be(195m);
        after.Total.Should().Be(19597m);
        after.Balance.Should().Be(0m);
    }

    [Fact]
    public void Paid_invoice_reopens_when_balance_becomes_due_again()
    {
        var invoice = new Invoice { RoomSubtotal = 1000m, TaxRate = 0m, AmountPaid = 1000m };
        invoice.Recalculate();
        invoice.Status.Should().Be(InvoiceStatus.Paid);

        invoice.AmountPaid = 0m; // payment deleted
        invoice.Recalculate();
        invoice.Status.Should().Be(InvoiceStatus.Pending);
        invoice.BalanceDue.Should().Be(1000m);
    }
}
