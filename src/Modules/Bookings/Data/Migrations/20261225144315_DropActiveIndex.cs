using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class DropActiveIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_bookings_held_by_active",
                schema: "bookings",
                table: "bookings");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_bookings_held_by_active",
                schema: "bookings",
                table: "bookings",
                column: "held_by",
                filter: "status IN ('Held', 'Confirmed')");
        }
    }
}
