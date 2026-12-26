using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StayFlow.Modules.Analytics.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialAnalytics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "analytics");

            migrationBuilder.CreateTable(
                name: "booking_projections",
                schema: "analytics",
                columns: table => new
                {
                    booking_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    listing_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    host_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    city = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    check_in = table.Column<DateOnly>(type: "date", nullable: false),
                    check_out = table.Column<DateOnly>(type: "date", nullable: false),
                    gross_amount = table.Column<long>(type: "bigint", nullable: false),
                    currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    is_cancelled = table.Column<bool>(type: "bit", nullable: false),
                    is_completed = table.Column<bool>(type: "bit", nullable: false),
                    escrow_released_recorded = table.Column<bool>(type: "bit", nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_booking_projections", x => x.booking_id);
                });

            migrationBuilder.CreateTable(
                name: "daily_bookings",
                schema: "analytics",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    listing_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    host_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    city = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    confirmed_count = table.Column<int>(type: "int", nullable: false),
                    cancelled_count = table.Column<int>(type: "int", nullable: false),
                    completed_count = table.Column<int>(type: "int", nullable: false),
                    booked_nights = table.Column<int>(type: "int", nullable: false),
                    gross_revenue = table.Column<long>(type: "bigint", nullable: false),
                    host_payout = table.Column<long>(type: "bigint", nullable: false),
                    refunds_amount = table.Column<long>(type: "bigint", nullable: false),
                    currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_daily_bookings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "listing_metrics",
                schema: "analytics",
                columns: table => new
                {
                    listing_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    host_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    city = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    is_active = table.Column<bool>(type: "bit", nullable: false),
                    confirmed_bookings = table.Column<int>(type: "int", nullable: false),
                    cancelled_bookings = table.Column<int>(type: "int", nullable: false),
                    completed_bookings = table.Column<int>(type: "int", nullable: false),
                    booked_nights = table.Column<int>(type: "int", nullable: false),
                    gross_revenue = table.Column<long>(type: "bigint", nullable: false),
                    host_payout = table.Column<long>(type: "bigint", nullable: false),
                    refunds_amount = table.Column<long>(type: "bigint", nullable: false),
                    currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listing_metrics", x => x.listing_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_daily_bookings_host_date",
                schema: "analytics",
                table: "daily_bookings",
                columns: new[] { "host_id", "date" });

            migrationBuilder.CreateIndex(
                name: "ux_daily_bookings_date_listing",
                schema: "analytics",
                table: "daily_bookings",
                columns: new[] { "date", "listing_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_listing_metrics_host_id",
                schema: "analytics",
                table: "listing_metrics",
                column: "host_id");

            migrationBuilder.CreateIndex(
                name: "ix_listing_metrics_is_active",
                schema: "analytics",
                table: "listing_metrics",
                column: "is_active");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "booking_projections",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "daily_bookings",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "listing_metrics",
                schema: "analytics");
        }
    }
}
