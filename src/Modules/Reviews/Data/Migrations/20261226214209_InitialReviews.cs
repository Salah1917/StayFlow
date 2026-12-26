using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StayFlow.Modules.Reviews.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "reviews");

            migrationBuilder.CreateTable(
                name: "listing_rating_aggregates",
                schema: "reviews",
                columns: table => new
                {
                    listing_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    review_count = table.Column<int>(type: "int", nullable: false),
                    avg_rating = table.Column<decimal>(type: "decimal(4,2)", precision: 4, scale: 2, nullable: false),
                    avg_cleanliness = table.Column<decimal>(type: "decimal(4,2)", precision: 4, scale: 2, nullable: false),
                    avg_accuracy = table.Column<decimal>(type: "decimal(4,2)", precision: 4, scale: 2, nullable: false),
                    avg_communication = table.Column<decimal>(type: "decimal(4,2)", precision: 4, scale: 2, nullable: false),
                    avg_location = table.Column<decimal>(type: "decimal(4,2)", precision: 4, scale: 2, nullable: false),
                    avg_check_in = table.Column<decimal>(type: "decimal(4,2)", precision: 4, scale: 2, nullable: false),
                    avg_value = table.Column<decimal>(type: "decimal(4,2)", precision: 4, scale: 2, nullable: false),
                    stars_1_count = table.Column<int>(type: "int", nullable: false),
                    stars_2_count = table.Column<int>(type: "int", nullable: false),
                    stars_3_count = table.Column<int>(type: "int", nullable: false),
                    stars_4_count = table.Column<int>(type: "int", nullable: false),
                    stars_5_count = table.Column<int>(type: "int", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listing_rating_aggregates", x => x.listing_id);
                });

            migrationBuilder.CreateTable(
                name: "review_reports",
                schema: "reviews",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    review_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    reporter_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_reports", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "reviews",
                schema: "reviews",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    booking_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    listing_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    reviewer_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    reviewee_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    direction = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    overall_rating = table.Column<int>(type: "int", nullable: false),
                    cleanliness = table.Column<int>(type: "int", nullable: true),
                    accuracy = table.Column<int>(type: "int", nullable: true),
                    communication = table.Column<int>(type: "int", nullable: true),
                    location = table.Column<int>(type: "int", nullable: true),
                    check_in = table.Column<int>(type: "int", nullable: true),
                    value = table.Column<int>(type: "int", nullable: true),
                    comment = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    private_feedback = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    host_response = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    host_responded_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    completed_at_utc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    window_closes_at_utc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    moderated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    moderated_by_admin_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    moderation_reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reviews", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_review_reports_review_id",
                schema: "reviews",
                table: "review_reports",
                column: "review_id");

            migrationBuilder.CreateIndex(
                name: "ix_reviews_listing_status",
                schema: "reviews",
                table: "reviews",
                columns: new[] { "listing_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_reviews_status_window",
                schema: "reviews",
                table: "reviews",
                columns: new[] { "status", "window_closes_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ux_reviews_booking_reviewer",
                schema: "reviews",
                table: "reviews",
                columns: new[] { "booking_id", "reviewer_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "listing_rating_aggregates",
                schema: "reviews");

            migrationBuilder.DropTable(
                name: "review_reports",
                schema: "reviews");

            migrationBuilder.DropTable(
                name: "reviews",
                schema: "reviews");
        }
    }
}
