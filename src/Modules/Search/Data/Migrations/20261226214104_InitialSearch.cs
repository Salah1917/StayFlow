using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace StayFlow.Modules.Search.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "search");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "listing_index",
                schema: "search",
                columns: table => new
                {
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    slug = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    location = table.Column<Point>(type: "geography(Point, 4326)", nullable: false),
                    property_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    room_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    max_guests = table.Column<int>(type: "integer", nullable: false),
                    bedrooms = table.Column<int>(type: "integer", nullable: false),
                    base_price = table.Column<long>(type: "bigint", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    avg_rating = table.Column<decimal>(type: "numeric(4,2)", precision: 4, scale: 2, nullable: false),
                    rating_count = table.Column<int>(type: "integer", nullable: false),
                    amenity_ids = table.Column<int[]>(type: "integer[]", nullable: false),
                    cover_photo_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    instant_book = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listing_index", x => x.listing_id);
                });

            migrationBuilder.CreateTable(
                name: "places",
                schema: "search",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    country_code = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    lat = table.Column<double>(type: "double precision", nullable: false),
                    lng = table.Column<double>(type: "double precision", nullable: false),
                    sw_lat = table.Column<double>(type: "double precision", nullable: false),
                    sw_lng = table.Column<double>(type: "double precision", nullable: false),
                    ne_lat = table.Column<double>(type: "double precision", nullable: false),
                    ne_lng = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_places", x => x.id);
                });

            migrationBuilder.InsertData(
                schema: "search",
                table: "places",
                columns: new[] { "id", "country_code", "lat", "lng", "name", "ne_lat", "ne_lng", "sw_lat", "sw_lng" },
                values: new object[,]
                {
                    { 1, "EG", 30.0444, 31.235700000000001, "Cairo", 30.199999999999999, 31.449999999999999, 29.850000000000001, 31.050000000000001 },
                    { 2, "EG", 31.200099999999999, 29.918700000000001, "Alexandria", 31.32, 30.050000000000001, 31.100000000000001, 29.800000000000001 },
                    { 3, "EG", 27.915800000000001, 34.329999999999998, "Sharm El Sheikh", 28.050000000000001, 34.450000000000003, 27.800000000000001, 34.200000000000003 },
                    { 4, "EG", 27.257899999999999, 33.811599999999999, "Hurghada", 27.399999999999999, 33.950000000000003, 27.100000000000001, 33.700000000000003 },
                    { 5, "EG", 25.687200000000001, 32.639600000000002, "Luxor", 25.800000000000001, 32.75, 25.550000000000001, 32.5 },
                    { 6, "AE", 25.204799999999999, 55.270800000000001, "Dubai", 25.399999999999999, 55.549999999999997, 24.949999999999999, 55.049999999999997 },
                    { 7, "GB", 51.507199999999997, -0.12759999999999999, "London", 51.68, 0.20000000000000001, 51.299999999999997, -0.45000000000000001 },
                    { 8, "FR", 48.8566, 2.3521999999999998, "Paris", 48.950000000000003, 2.5, 48.75, 2.2000000000000002 },
                    { 9, "US", 40.712800000000001, -74.006, "New York", 40.899999999999999, -73.75, 40.549999999999997, -74.200000000000003 },
                    { 10, "TR", 41.008200000000002, 28.978400000000001, "Istanbul", 41.200000000000003, 29.25, 40.850000000000001, 28.699999999999999 }
                });

            migrationBuilder.CreateIndex(
                name: "ix_listing_index_amenities_gin",
                schema: "search",
                table: "listing_index",
                column: "amenity_ids")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_listing_index_avg_rating",
                schema: "search",
                table: "listing_index",
                column: "avg_rating");

            migrationBuilder.CreateIndex(
                name: "ix_listing_index_base_price",
                schema: "search",
                table: "listing_index",
                column: "base_price");

            migrationBuilder.CreateIndex(
                name: "ix_listing_index_location_gist",
                schema: "search",
                table: "listing_index",
                column: "location")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "ix_places_name",
                schema: "search",
                table: "places",
                column: "name");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "listing_index",
                schema: "search");

            migrationBuilder.DropTable(
                name: "places",
                schema: "search");
        }
    }
}
