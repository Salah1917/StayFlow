using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StayFlow.Modules.Booking.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCalendarExclusionConstraint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Why raw SQL: EF Core's Npgsql provider cannot express GiST exclusion constraints
            // over daterange columns. This database constraint is the single source of truth
            // enforcing the no-double-booking invariant across both guest bookings and host blocks
            // using half-open [check_in, check_out) ranges so back-to-back stays succeed while
            // any overlapping active ranges fail atomically with SQLSTATE 23P01.
            migrationBuilder.Sql(
                """
                CREATE EXTENSION IF NOT EXISTS btree_gist;
                ALTER TABLE booking.calendar_entries
                  ADD CONSTRAINT no_overlapping_entries
                  EXCLUDE USING gist (listing_id WITH =, stay_range WITH &&)
                  WHERE (is_active);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE booking.calendar_entries
                  DROP CONSTRAINT IF EXISTS no_overlapping_entries;
                """);
        }
    }
}
