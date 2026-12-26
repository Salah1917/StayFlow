using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace StayFlow.Modules.Listings.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialListings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "listings");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "amenities",
                schema: "listings",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    slug = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    category = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_amenities", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "listings",
                schema: "listings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    host_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    slug = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    description = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    property_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    room_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    max_guests = table.Column<int>(type: "integer", nullable: false),
                    bedrooms = table.Column<int>(type: "integer", nullable: false),
                    beds = table.Column<int>(type: "integer", nullable: false),
                    bathrooms = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: false),
                    address_line1 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    address_city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    address_region = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    address_country = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    address_postal_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    location = table.Column<Point>(type: "geography(Point, 4326)", nullable: false),
                    time_zone = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    rule_smoking = table.Column<bool>(type: "boolean", nullable: false),
                    rule_pets = table.Column<bool>(type: "boolean", nullable: false),
                    rule_parties = table.Column<bool>(type: "boolean", nullable: false),
                    rule_quiet_hours = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    cancellation_policy = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    unpublished_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wishlist_items",
                schema: "listings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wishlist_items", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "listing_amenities",
                schema: "listings",
                columns: table => new
                {
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amenity_id = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listing_amenities", x => new { x.listing_id, x.amenity_id });
                    table.ForeignKey(
                        name: "FK_listing_amenities_amenities_amenity_id",
                        column: x => x.amenity_id,
                        principalSchema: "listings",
                        principalTable: "amenities",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_listing_amenities_listings_listing_id",
                        column: x => x.listing_id,
                        principalSchema: "listings",
                        principalTable: "listings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                schema: "listings",
                table: "amenities",
                columns: new[] { "id", "category", "name", "slug" },
                values: new object[,]
                {
                    { 1, "Basics", "Wi-Fi", "wifi" },
                    { 2, "Basics", "Air Conditioning", "air-conditioning" },
                    { 3, "Basics", "Heating", "heating" },
                    { 4, "Basics", "Dedicated Workspace", "dedicated-workspace" },
                    { 5, "Basics", "Washer", "washer" },
                    { 6, "Basics", "TV", "tv" },
                    { 7, "Safety", "Smoke Alarm", "smoke-alarm" },
                    { 8, "Safety", "Carbon Monoxide Alarm", "co-alarm" },
                    { 9, "Safety", "Fire Extinguisher", "fire-extinguisher" },
                    { 10, "Safety", "First Aid Kit", "first-aid-kit" },
                    { 11, "Kitchen", "Kitchen", "kitchen" },
                    { 12, "Kitchen", "Refrigerator", "refrigerator" },
                    { 13, "Kitchen", "Stove", "stove" },
                    { 14, "Kitchen", "Coffee Maker", "coffee-maker" },
                    { 15, "Kitchen", "Dishwasher", "dishwasher" },
                    { 16, "Outdoor", "Pool", "pool" },
                    { 17, "Outdoor", "Patio or Balcony", "patio-balcony" },
                    { 18, "Outdoor", "Free Parking", "free-parking" },
                    { 19, "Outdoor", "BBQ Grill", "bbq-grill" },
                    { 20, "Outdoor", "Garden", "garden" }
                });

            migrationBuilder.CreateIndex(
                name: "ux_amenities_slug",
                schema: "listings",
                table: "amenities",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_listing_amenities_amenity_id",
                schema: "listings",
                table: "listing_amenities",
                column: "amenity_id");

            migrationBuilder.CreateIndex(
                name: "ix_listings_host_status",
                schema: "listings",
                table: "listings",
                columns: new[] { "host_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_listings_location_gist",
                schema: "listings",
                table: "listings",
                column: "location")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "ux_listings_slug",
                schema: "listings",
                table: "listings",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_wishlist_items_user_listing",
                schema: "listings",
                table: "wishlist_items",
                columns: new[] { "user_id", "listing_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "listing_amenities",
                schema: "listings");

            migrationBuilder.DropTable(
                name: "wishlist_items",
                schema: "listings");

            migrationBuilder.DropTable(
                name: "amenities",
                schema: "listings");

            migrationBuilder.DropTable(
                name: "listings",
                schema: "listings");
        }
    }
}
