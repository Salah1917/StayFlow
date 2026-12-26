using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace StayFlow.Modules.Booking.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialBooking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "booking");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:btree_gist", ",,");

            migrationBuilder.CreateTable(
                name: "calendar_entries",
                schema: "booking",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stay_range = table.Column<NpgsqlRange<DateOnly>>(type: "daterange", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_calendar_entries", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "listing_booking_settings",
                schema: "booking",
                columns: table => new
                {
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    min_nights = table.Column<int>(type: "integer", nullable: false),
                    max_nights = table.Column<int>(type: "integer", nullable: false),
                    advance_notice_days = table.Column<int>(type: "integer", nullable: false),
                    booking_window_days = table.Column<int>(type: "integer", nullable: false),
                    check_in_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    check_out_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    instant_book = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listing_booking_settings", x => x.listing_id);
                });

            migrationBuilder.CreateTable(
                name: "listing_pricings",
                schema: "booking",
                columns: table => new
                {
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    base_price = table.Column<long>(type: "bigint", nullable: false),
                    weekend_price = table.Column<long>(type: "bigint", nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    cleaning_fee = table.Column<long>(type: "bigint", nullable: false),
                    weekly_discount_percent = table.Column<int>(type: "integer", nullable: false),
                    monthly_discount_percent = table.Column<int>(type: "integer", nullable: false),
                    seasonal_rules = table.Column<string>(type: "jsonb", nullable: false),
                    date_overrides = table.Column<string>(type: "jsonb", nullable: false),
                    early_bird_min_days = table.Column<int>(type: "integer", nullable: true),
                    early_bird_discount_percent = table.Column<int>(type: "integer", nullable: false),
                    last_minute_max_days = table.Column<int>(type: "integer", nullable: true),
                    last_minute_discount_percent = table.Column<int>(type: "integer", nullable: false),
                    occupancy_threshold_percent = table.Column<int>(type: "integer", nullable: true),
                    occupancy_surge_percent = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listing_pricings", x => x.listing_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_calendar_entries_listing_active",
                schema: "booking",
                table: "calendar_entries",
                columns: new[] { "listing_id", "is_active" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "calendar_entries",
                schema: "booking");

            migrationBuilder.DropTable(
                name: "listing_booking_settings",
                schema: "booking");

            migrationBuilder.DropTable(
                name: "listing_pricings",
                schema: "booking");
        }
    }
}
