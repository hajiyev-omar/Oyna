using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class CountConfirmedBookings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_bookings_held_by_active",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.CreateIndex(
                name: "ix_bookings_held_by_active",
                schema: "bookings",
                table: "bookings",
                column: "held_by",
                filter: "status IN ('Held', 'Collecting', 'Confirmed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_bookings_held_by_active",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.CreateIndex(
                name: "ix_bookings_held_by_active",
                schema: "bookings",
                table: "bookings",
                column: "held_by",
                filter: "status IN ('Held', 'Collecting')");
        }
    }
}
