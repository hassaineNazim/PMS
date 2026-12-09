using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pms.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHotelOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "booking_engine_enabled",
                table: "tenants",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "business_date",
                table: "tenants",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<TimeOnly>(
                name: "check_in_time",
                table: "tenants",
                type: "time without time zone",
                nullable: false,
                defaultValue: new TimeOnly(14, 0, 0));

            migrationBuilder.AddColumn<TimeOnly>(
                name: "check_out_time",
                table: "tenants",
                type: "time without time zone",
                nullable: false,
                defaultValue: new TimeOnly(12, 0, 0));

            migrationBuilder.AddColumn<string>(
                name: "time_zone_id",
                table: "tenants",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "Africa/Algiers");

            migrationBuilder.AddColumn<Guid>(
                name: "agency_account_id",
                table: "reservations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "cancellation_deadline_hours",
                table: "reservations",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "cancellation_fee",
                table: "reservations",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "cancellation_penalty",
                table: "reservations",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<decimal>(
                name: "cancellation_penalty_percent",
                table: "reservations",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "cancellation_reason",
                table: "reservations",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "cancelled_at",
                table: "reservations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "channel_id",
                table: "reservations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "company_account_id",
                table: "reservations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "confirmation_code",
                table: "reservations",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "deposit_due_date",
                table: "reservations",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "deposit_required",
                table: "reservations",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "external_reference",
                table: "reservations",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "group_block_id",
                table: "reservations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "guarantee_reference",
                table: "reservations",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "guarantee_type",
                table: "reservations",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<decimal>(
                name: "negotiated_rate",
                table: "reservations",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "no_show_penalty",
                table: "reservations",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<decimal>(
                name: "no_show_penalty_percent",
                table: "reservations",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "non_refundable",
                table: "reservations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "rate_plan_id",
                table: "reservations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "room_folio_id",
                table: "reservations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "business_date",
                table: "payments",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<Guid>(
                name: "folio_id",
                table: "payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "company_account_id",
                table: "invoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "due_date",
                table: "invoices",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "folio_id",
                table: "invoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "includes_stay",
                table: "invoices",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_reminder_at",
                table: "invoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "reminder_count",
                table: "invoices",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "business_date",
                table: "charges",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<Guid>(
                name: "folio_id",
                table: "charges",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "user_name",
                table: "audit_logs",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "channel_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    inbound = table.Column<bool>(type: "boolean", nullable: false),
                    external_reference = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    success = table.Column<bool>(type: "boolean", nullable: false),
                    error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    payload = table.Column<string>(type: "jsonb", nullable: true),
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_channel_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "channels",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    commission_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    secret = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    push_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    push_api_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    last_push_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_push_success = table.Column<bool>(type: "boolean", nullable: true),
                    last_push_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    last_push_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_channels", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "company_accounts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    contact_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    country = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    tax_id = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    stat_id = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    trade_register = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    tax_article = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    allow_direct_billing = table.Column<bool>(type: "boolean", nullable: false),
                    credit_limit = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    payment_terms_days = table.Column<int>(type: "integer", nullable: false),
                    commission_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company_accounts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "night_audits",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    rooms_available = table.Column<int>(type: "integer", nullable: false),
                    rooms_occupied = table.Column<int>(type: "integer", nullable: false),
                    arrivals = table.Column<int>(type: "integer", nullable: false),
                    departures = table.Column<int>(type: "integer", nullable: false),
                    no_shows = table.Column<int>(type: "integer", nullable: false),
                    cancellations = table.Column<int>(type: "integer", nullable: false),
                    room_revenue = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    meal_plan_revenue = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    extras_revenue = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    payments_total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    occupancy_rate = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    average_daily_rate = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    rev_par = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    details = table.Column<string>(type: "jsonb", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_night_audits", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "rate_plans",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    is_public = table.Column<bool>(type: "boolean", nullable: false),
                    price_adjustment_percent = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    price_adjustment_amount = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    included_meal_plan = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    min_nights = table.Column<int>(type: "integer", nullable: false),
                    max_nights = table.Column<int>(type: "integer", nullable: true),
                    min_advance_days = table.Column<int>(type: "integer", nullable: false),
                    company_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requires_guarantee = table.Column<bool>(type: "boolean", nullable: false),
                    cancellation_deadline_hours = table.Column<int>(type: "integer", nullable: false),
                    cancellation_penalty = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    cancellation_penalty_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    no_show_penalty = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    no_show_penalty_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    deposit_rule = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    deposit_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    deposit_due_days = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rate_plans", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "rate_restrictions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    rate_plan_id = table.Column<Guid>(type: "uuid", nullable: true),
                    room_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    min_stay = table.Column<int>(type: "integer", nullable: true),
                    max_stay = table.Column<int>(type: "integer", nullable: true),
                    closed_to_arrival = table.Column<bool>(type: "boolean", nullable: false),
                    closed_to_departure = table.Column<bool>(type: "boolean", nullable: false),
                    stop_sell = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rate_restrictions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "role_permissions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    permissions = table.Column<List<string>>(type: "text[]", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_role_permissions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "channel_mappings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    room_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rate_plan_id = table.Column<Guid>(type: "uuid", nullable: true),
                    external_room_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    external_rate_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_channel_mappings", x => x.id);
                    table.ForeignKey(
                        name: "fk_channel_mappings_channels_channel_id",
                        column: x => x.channel_id,
                        principalTable: "channels",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "folios",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    payer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    company_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    transferred_to_account_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_folios", x => x.id);
                    table.ForeignKey(
                        name: "fk_folios_company_accounts_company_account_id",
                        column: x => x.company_account_id,
                        principalTable: "company_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_folios_reservations_reservation_id",
                        column: x => x.reservation_id,
                        principalTable: "reservations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "group_blocks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    company_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    contact_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    contact_email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    contact_phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    arrival_date = table.Column<DateOnly>(type: "date", nullable: false),
                    departure_date = table.Column<DateOnly>(type: "date", nullable: false),
                    cutoff_date = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    meal_plan = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rooms_billed_to_account = table.Column<bool>(type: "boolean", nullable: false),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    released_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_group_blocks", x => x.id);
                    table.ForeignKey(
                        name: "fk_group_blocks_company_accounts_company_account_id",
                        column: x => x.company_account_id,
                        principalTable: "company_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "group_block_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_block_id = table.Column<Guid>(type: "uuid", nullable: false),
                    room_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rooms = table.Column<int>(type: "integer", nullable: false),
                    rate_per_night = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_group_block_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_group_block_lines_group_blocks_group_block_id",
                        column: x => x.group_block_id,
                        principalTable: "group_blocks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_reservations_agency_account_id",
                table: "reservations",
                column: "agency_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_reservations_channel_id_external_reference",
                table: "reservations",
                columns: new[] { "channel_id", "external_reference" });

            migrationBuilder.CreateIndex(
                name: "ix_reservations_company_account_id",
                table: "reservations",
                column: "company_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_reservations_group_block_id",
                table: "reservations",
                column: "group_block_id");

            migrationBuilder.CreateIndex(
                name: "ix_reservations_rate_plan_id",
                table: "reservations",
                column: "rate_plan_id");

            migrationBuilder.CreateIndex(
                name: "ix_reservations_tenant_id_confirmation_code",
                table: "reservations",
                columns: new[] { "tenant_id", "confirmation_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_payments_folio_id",
                table: "payments",
                column: "folio_id");

            migrationBuilder.CreateIndex(
                name: "ix_payments_tenant_id_business_date",
                table: "payments",
                columns: new[] { "tenant_id", "business_date" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_company_account_id",
                table: "invoices",
                column: "company_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_invoices_folio_id",
                table: "invoices",
                column: "folio_id");

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_company_account_id",
                table: "invoices",
                columns: new[] { "tenant_id", "company_account_id" });

            migrationBuilder.CreateIndex(
                name: "ix_charges_folio_id",
                table: "charges",
                column: "folio_id");

            migrationBuilder.CreateIndex(
                name: "ix_charges_tenant_id_business_date",
                table: "charges",
                columns: new[] { "tenant_id", "business_date" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_tenant_id_entity_type_entity_id",
                table: "audit_logs",
                columns: new[] { "tenant_id", "entity_type", "entity_id" });

            migrationBuilder.CreateIndex(
                name: "ix_channel_mappings_channel_id_external_room_code_external_rat",
                table: "channel_mappings",
                columns: new[] { "channel_id", "external_room_code", "external_rate_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_channel_messages_channel_id_created_at",
                table: "channel_messages",
                columns: new[] { "channel_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_channels_tenant_id_code",
                table: "channels",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_company_accounts_tenant_id_code",
                table: "company_accounts",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_folios_company_account_id",
                table: "folios",
                column: "company_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_folios_reservation_id_number",
                table: "folios",
                columns: new[] { "reservation_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_group_block_lines_group_block_id",
                table: "group_block_lines",
                column: "group_block_id");

            migrationBuilder.CreateIndex(
                name: "ix_group_blocks_company_account_id",
                table: "group_blocks",
                column: "company_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_group_blocks_tenant_id_arrival_date_departure_date",
                table: "group_blocks",
                columns: new[] { "tenant_id", "arrival_date", "departure_date" });

            migrationBuilder.CreateIndex(
                name: "ix_group_blocks_tenant_id_code",
                table: "group_blocks",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_night_audits_tenant_id_business_date",
                table: "night_audits",
                columns: new[] { "tenant_id", "business_date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rate_plans_tenant_id_code",
                table: "rate_plans",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rate_restrictions_tenant_id_date_rate_plan_id_room_type",
                table: "rate_restrictions",
                columns: new[] { "tenant_id", "date", "rate_plan_id", "room_type" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_role_permissions_tenant_id_role",
                table: "role_permissions",
                columns: new[] { "tenant_id", "role" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_invoices_company_accounts_company_account_id",
                table: "invoices",
                column: "company_account_id",
                principalTable: "company_accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_reservations_channels_channel_id",
                table: "reservations",
                column: "channel_id",
                principalTable: "channels",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_reservations_company_accounts_agency_account_id",
                table: "reservations",
                column: "agency_account_id",
                principalTable: "company_accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_reservations_company_accounts_company_account_id",
                table: "reservations",
                column: "company_account_id",
                principalTable: "company_accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_reservations_group_blocks_group_block_id",
                table: "reservations",
                column: "group_block_id",
                principalTable: "group_blocks",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_reservations_rate_plans_rate_plan_id",
                table: "reservations",
                column: "rate_plan_id",
                principalTable: "rate_plans",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // ---- Existing data ----
            // The business day starts today; past postings belong to the local day they were made.
            migrationBuilder.Sql("UPDATE tenants SET business_date = (now() AT TIME ZONE 'Africa/Algiers')::date;");
            migrationBuilder.Sql("UPDATE charges SET business_date = (posted_at AT TIME ZONE 'Africa/Algiers')::date;");
            migrationBuilder.Sql("UPDATE payments SET business_date = (paid_at AT TIME ZONE 'Africa/Algiers')::date;");

            // Every stay gets its main folio; existing charges, payments and invoices go on it.
            migrationBuilder.Sql("""
                INSERT INTO folios (id, tenant_id, reservation_id, number, name, payer, created_at, updated_at)
                SELECT gen_random_uuid(), r.tenant_id, r.id, 1, 'Principal', 'Guest', now(), now()
                FROM reservations r
                WHERE NOT EXISTS (SELECT 1 FROM folios f WHERE f.reservation_id = r.id AND f.number = 1);
                """);
            migrationBuilder.Sql("""
                UPDATE charges c SET folio_id = f.id FROM folios f
                WHERE f.reservation_id = c.reservation_id AND f.number = 1 AND c.folio_id IS NULL;
                UPDATE payments p SET folio_id = f.id FROM folios f
                WHERE f.reservation_id = p.reservation_id AND f.number = 1 AND p.folio_id IS NULL;
                UPDATE invoices i SET folio_id = f.id FROM folios f
                WHERE f.reservation_id = i.reservation_id AND f.number = 1 AND i.folio_id IS NULL;
                """);

            // Confirmation numbers for the bookings made before they existed.
            migrationBuilder.Sql("""
                UPDATE reservations
                SET confirmation_code = 'R' || upper(substr(md5(random()::text || id::text), 1, 7))
                WHERE confirmation_code IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_invoices_company_accounts_company_account_id",
                table: "invoices");

            migrationBuilder.DropForeignKey(
                name: "fk_reservations_channels_channel_id",
                table: "reservations");

            migrationBuilder.DropForeignKey(
                name: "fk_reservations_company_accounts_agency_account_id",
                table: "reservations");

            migrationBuilder.DropForeignKey(
                name: "fk_reservations_company_accounts_company_account_id",
                table: "reservations");

            migrationBuilder.DropForeignKey(
                name: "fk_reservations_group_blocks_group_block_id",
                table: "reservations");

            migrationBuilder.DropForeignKey(
                name: "fk_reservations_rate_plans_rate_plan_id",
                table: "reservations");

            migrationBuilder.DropTable(
                name: "channel_mappings");

            migrationBuilder.DropTable(
                name: "channel_messages");

            migrationBuilder.DropTable(
                name: "folios");

            migrationBuilder.DropTable(
                name: "group_block_lines");

            migrationBuilder.DropTable(
                name: "night_audits");

            migrationBuilder.DropTable(
                name: "rate_plans");

            migrationBuilder.DropTable(
                name: "rate_restrictions");

            migrationBuilder.DropTable(
                name: "role_permissions");

            migrationBuilder.DropTable(
                name: "channels");

            migrationBuilder.DropTable(
                name: "group_blocks");

            migrationBuilder.DropTable(
                name: "company_accounts");

            migrationBuilder.DropIndex(
                name: "ix_reservations_agency_account_id",
                table: "reservations");

            migrationBuilder.DropIndex(
                name: "ix_reservations_channel_id_external_reference",
                table: "reservations");

            migrationBuilder.DropIndex(
                name: "ix_reservations_company_account_id",
                table: "reservations");

            migrationBuilder.DropIndex(
                name: "ix_reservations_group_block_id",
                table: "reservations");

            migrationBuilder.DropIndex(
                name: "ix_reservations_rate_plan_id",
                table: "reservations");

            migrationBuilder.DropIndex(
                name: "ix_reservations_tenant_id_confirmation_code",
                table: "reservations");

            migrationBuilder.DropIndex(
                name: "ix_payments_folio_id",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "ix_payments_tenant_id_business_date",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "ix_invoices_company_account_id",
                table: "invoices");

            migrationBuilder.DropIndex(
                name: "ix_invoices_folio_id",
                table: "invoices");

            migrationBuilder.DropIndex(
                name: "ix_invoices_tenant_id_company_account_id",
                table: "invoices");

            migrationBuilder.DropIndex(
                name: "ix_charges_folio_id",
                table: "charges");

            migrationBuilder.DropIndex(
                name: "ix_charges_tenant_id_business_date",
                table: "charges");

            migrationBuilder.DropIndex(
                name: "ix_audit_logs_tenant_id_entity_type_entity_id",
                table: "audit_logs");

            migrationBuilder.DropColumn(
                name: "booking_engine_enabled",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "business_date",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "check_in_time",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "check_out_time",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "time_zone_id",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "agency_account_id",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "cancellation_deadline_hours",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "cancellation_fee",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "cancellation_penalty",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "cancellation_penalty_percent",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "cancellation_reason",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "cancelled_at",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "channel_id",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "company_account_id",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "confirmation_code",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "deposit_due_date",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "deposit_required",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "external_reference",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "group_block_id",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "guarantee_reference",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "guarantee_type",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "negotiated_rate",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "no_show_penalty",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "no_show_penalty_percent",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "non_refundable",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "rate_plan_id",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "room_folio_id",
                table: "reservations");

            migrationBuilder.DropColumn(
                name: "business_date",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "folio_id",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "company_account_id",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "due_date",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "folio_id",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "includes_stay",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "last_reminder_at",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "reminder_count",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "business_date",
                table: "charges");

            migrationBuilder.DropColumn(
                name: "folio_id",
                table: "charges");

            migrationBuilder.DropColumn(
                name: "user_name",
                table: "audit_logs");
        }
    }
}
