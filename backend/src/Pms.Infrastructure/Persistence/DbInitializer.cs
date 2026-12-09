using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Pms.Application.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;

namespace Pms.Infrastructure.Persistence;

/// <summary>
/// Applies migrations, installs the database-level no-double-booking guarantee,
/// and seeds a demo tenant on first run. Safe to call on every startup.
/// </summary>
public class DbInitializer(
    AppDbContext db,
    IPasswordHasher hasher,
    IConfiguration config,
    ILogger<DbInitializer> logger)
{
    private const int MinimumAdminPasswordLength = 8;

    /// <summary>
    /// Password of the first admin: <c>Seed:AdminPassword</c> when set (admin123 in
    /// appsettings.Development.json), otherwise a random one that is logged once —
    /// never a well-known default on a real deployment.
    /// </summary>
    private (string Password, bool Generated) ResolveAdminPassword()
    {
        var configured = config["Seed:AdminPassword"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (configured.Length < MinimumAdminPasswordLength)
                throw new InvalidOperationException(
                    $"Seed:AdminPassword must be at least {MinimumAdminPasswordLength} characters.");
            return (configured, false);
        }
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";
        return (RandomNumberGenerator.GetString(alphabet, 16), true);
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        if (db.Database.IsNpgsql())
        {
            logger.LogInformation("Applying database migrations…");
            await db.Database.MigrateAsync(ct);
            await EnsureNoDoubleBookingConstraintAsync(ct);
            await EnsureAppendOnlyAuditLogAsync(ct);
        }
        else
        {
            await db.Database.EnsureCreatedAsync(ct);
        }

        await SeedDemoTenantAsync(ct);
        await SeedHotelOperationsDemoAsync(ct);
    }

    /// <summary>
    /// The audit trail is append-only at the database level too: a trigger rejects any
    /// UPDATE or DELETE on audit_logs, whoever runs it. Idempotent.
    /// </summary>
    private async Task EnsureAppendOnlyAuditLogAsync(CancellationToken ct)
    {
        const string sql = """
            CREATE OR REPLACE FUNCTION audit_logs_append_only() RETURNS trigger AS $$
            BEGIN
                RAISE EXCEPTION 'audit_logs is append-only (% refused)', TG_OP;
            END $$ LANGUAGE plpgsql;
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_trigger WHERE tgname = 'audit_logs_no_update_delete') THEN
                    CREATE TRIGGER audit_logs_no_update_delete
                        BEFORE UPDATE OR DELETE ON audit_logs
                        FOR EACH ROW EXECUTE FUNCTION audit_logs_append_only();
                END IF;
            END $$;
            """;
        await db.Database.ExecuteSqlRawAsync(sql, ct);
    }

    /// <summary>
    /// Demo rate plans, a company, an agency and a channel for the demo establishment,
    /// added once (also on databases created before these modules existed).
    /// </summary>
    private async Task SeedHotelOperationsDemoAsync(CancellationToken ct)
    {
        var tenant = await db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Slug == "demo", ct);
        if (tenant is null || await db.RatePlans.IgnoreQueryFilters().AnyAsync(p => p.TenantId == tenant.Id, ct))
            return;

        logger.LogInformation("Seeding demo rate plans, accounts and channel…");
        var company = new CompanyAccount
        {
            TenantId = tenant.Id, Code = "EXEMPLE", Name = "Société Exemple SPA", Type = AccountType.Company,
            ContactName = "Service achats", Email = "achats@exemple.dz", City = "Alger", Country = "Algérie",
            TaxId = "000016009876543", AllowDirectBilling = true, CreditLimit = 500000m, PaymentTermsDays = 30
        };
        var agency = new CompanyAccount
        {
            TenantId = tenant.Id, Code = "VOYDEMO", Name = "Voyages Démo", Type = AccountType.TravelAgency,
            Email = "resa@voyages-demo.dz", City = "Oran", Country = "Algérie", CommissionPercent = 10m,
            AllowDirectBilling = true, PaymentTermsDays = 15
        };
        db.CompanyAccounts.AddRange(company, agency);

        var bar = new RatePlan
        {
            TenantId = tenant.Id, Code = "BAR", Name = "Tarif public flexible", Kind = RatePlanKind.Public,
            Description = "Annulation gratuite jusqu'à 24 h avant l'arrivée.",
            CancellationDeadlineHours = 24, CancellationPenalty = StayAmountRule.FirstNight,
            NoShowPenalty = StayAmountRule.FirstNight
        };
        var nrf = new RatePlan
        {
            TenantId = tenant.Id, Code = "NRF", Name = "Non remboursable -10 %", Kind = RatePlanKind.NonRefundable,
            Description = "Prépayé, non annulable, non modifiable.", PriceAdjustmentPercent = -10m, RequiresGuarantee = true,
            CancellationPenalty = StayAmountRule.FullStay, NoShowPenalty = StayAmountRule.FullStay,
            DepositRule = StayAmountRule.FullStay, DepositDueDays = 0
        };
        var bb = new RatePlan
        {
            TenantId = tenant.Id, Code = "BB", Name = "Chambre + petit-déjeuner", Kind = RatePlanKind.Package,
            Description = "Petit-déjeuner buffet inclus.", PriceAdjustmentPercent = 8m,
            IncludedMealPlan = MealPlan.BedAndBreakfast, CancellationDeadlineHours = 48,
            CancellationPenalty = StayAmountRule.FirstNight, NoShowPenalty = StayAmountRule.FirstNight, MinNights = 2
        };
        var corp = new RatePlan
        {
            TenantId = tenant.Id, Code = "CORP-EX", Name = "Tarif négocié Société Exemple", Kind = RatePlanKind.Corporate,
            PriceAdjustmentPercent = -15m, IsPublic = false, CompanyAccountId = company.Id,
            CancellationDeadlineHours = 18, CancellationPenalty = StayAmountRule.FirstNight,
            NoShowPenalty = StayAmountRule.FirstNight
        };
        db.RatePlans.AddRange(bar, nrf, bb, corp);

        var channel = new Channel
        {
            TenantId = tenant.Id, Code = "OTA", Name = "OTA Démo", CommissionPercent = 15m,
            Secret = HotelData.RandomSecret()
        };
        channel.Mappings.AddRange(
        [
            new ChannelMapping { TenantId = tenant.Id, ChannelId = channel.Id, RoomType = RoomType.Double, RatePlanId = bar.Id, ExternalRoomCode = "DBL", ExternalRateCode = "BAR" },
            new ChannelMapping { TenantId = tenant.Id, ChannelId = channel.Id, RoomType = RoomType.Double, RatePlanId = nrf.Id, ExternalRoomCode = "DBL", ExternalRateCode = "NRF" },
            new ChannelMapping { TenantId = tenant.Id, ChannelId = channel.Id, RoomType = RoomType.Suite, RatePlanId = bar.Id, ExternalRoomCode = "STE", ExternalRateCode = "BAR" }
        ]);
        db.Channels.Add(channel);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Installs a PostgreSQL EXCLUDE constraint that makes overlapping bookings for
    /// the same room physically impossible — the ultimate guard against a race
    /// between two receptionists confirming the same room at the same instant.
    /// Idempotent.
    /// </summary>
    private async Task EnsureNoDoubleBookingConstraintAsync(CancellationToken ct)
    {
        const string sql = """
            CREATE EXTENSION IF NOT EXISTS btree_gist;
            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM pg_constraint WHERE conname = 'no_overlapping_bookings'
                ) THEN
                    ALTER TABLE reservations
                        ADD CONSTRAINT no_overlapping_bookings
                        EXCLUDE USING gist (
                            room_id WITH =,
                            daterange(check_in, check_out, '[)') WITH &&
                        ) WHERE (status IN ('Confirmed', 'CheckedIn'));
                END IF;
            END $$;
            """;
        await db.Database.ExecuteSqlRawAsync(sql, ct);
        logger.LogInformation("No-double-booking EXCLUDE constraint ensured.");
    }

    private async Task SeedDemoTenantAsync(CancellationToken ct)
    {
        if (await db.Tenants.IgnoreQueryFilters().AnyAsync(ct))
            return;

        logger.LogInformation("Seeding demo tenant…");

        var tenant = new Tenant
        {
            Name = "Hôtel Démo",
            LegalName = "Hôtel Démo SARL",
            Slug = "demo",
            City = "Alger",
            Country = "Algérie",
            Currency = "DZD",
            DefaultTaxRate = 9.00m,
            ContactEmail = "contact@hoteldemo.dz",
            Phone = "+213 21 00 00 00",
            Address = "12 Rue Didouche Mourad",
            IsActive = true,
            // Algerian legal identifiers (demo values)
            TaxId = "000216001234567",
            StatId = "0982160012345",
            TradeRegister = "16/00-1234567B23",
            TaxArticle = "16550123456",
            FiscalStampEnabled = true,
            FiscalStampRate = 1.00m,
            FiscalStampMinimum = 5.00m,
            // Meal plan supplements (per person, per night)
            BreakfastSupplement = 800m,
            HalfBoardSupplement = 2500m,
            FullBoardSupplement = 4000m
        };
        tenant.License = new License
        {
            TenantId = tenant.Id,
            Key = "DEMO-0000-0000-0000",
            Plan = LicensePlan.Professional,
            MaxRooms = 0,
            MaxUsers = 0,
            ValidFrom = DateTimeOffset.UtcNow.AddDays(-1),
            ValidUntil = DateTimeOffset.UtcNow.AddYears(5),
            IsActive = true
        };
        db.Tenants.Add(tenant);

        var (adminPassword, generated) = ResolveAdminPassword();
        db.Users.Add(new User
        {
            TenantId = tenant.Id,
            Email = "admin@demo.com",
            PasswordHash = hasher.Hash(adminPassword),
            FullName = "Administrateur Démo",
            Role = UserRole.Admin,
            IsActive = true
        });

        var rooms = new[]
        {
            new Room { TenantId = tenant.Id, Number = "101", Type = RoomType.Single, Floor = 1, Capacity = 1, PricePerNight = 8900m },
            new Room { TenantId = tenant.Id, Number = "102", Type = RoomType.Double, Floor = 1, Capacity = 2, PricePerNight = 12900m },
            new Room { TenantId = tenant.Id, Number = "201", Type = RoomType.Suite, Floor = 2, Capacity = 4, PricePerNight = 29900m },
            new Room { TenantId = tenant.Id, Number = "202", Type = RoomType.Deluxe, Floor = 2, Capacity = 3, PricePerNight = 19900m }
        };
        db.Rooms.AddRange(rooms);

        db.Guests.AddRange(
            new Guest { TenantId = tenant.Id, FirstName = "Jean", LastName = "Dupont", Email = "jean.dupont@email.com", Language = "fr" },
            new Guest { TenantId = tenant.Id, FirstName = "John", LastName = "Smith", Email = "john.smith@email.com", Language = "en" });

        db.Staff.AddRange(
            new Staff { TenantId = tenant.Id, FirstName = "Marie", LastName = "Laurent", Email = "marie.laurent@hotel.dz", Role = StaffRole.Manager, Department = "Direction", HireDate = new DateOnly(2020, 3, 15), Status = StaffStatus.Active },
            new Staff { TenantId = tenant.Id, FirstName = "Pierre", LastName = "Martin", Email = "pierre.martin@hotel.dz", Role = StaffRole.Receptionist, Department = "Réception", HireDate = new DateOnly(2021, 6, 1), Status = StaffStatus.Active },
            new Staff { TenantId = tenant.Id, FirstName = "Sophie", LastName = "Bernard", Email = "sophie.bernard@hotel.dz", Role = StaffRole.Housekeeper, Department = "Étages", HireDate = new DateOnly(2022, 1, 10), Status = StaffStatus.Active });

        await db.SaveChangesAsync(ct);
        if (generated)
            logger.LogWarning(
                "Initial admin created: admin@demo.com, establishment 'demo'. Generated admin password: {Password} " +
                "(shown only once - change it, or set Seed:AdminPassword before the first start).", adminPassword);
        else
            logger.LogInformation("Initial admin created: admin@demo.com, establishment 'demo' (password from Seed:AdminPassword).");
    }
}
