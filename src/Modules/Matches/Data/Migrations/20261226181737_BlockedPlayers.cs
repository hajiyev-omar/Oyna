using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Matches.Data.Migrations
{
    /// <inheritdoc />
    public partial class BlockedPlayers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_status",
                schema: "matches",
                table: "seats");

            migrationBuilder.AddCheckConstraint(
                name: "ck_status",
                schema: "matches",
                table: "seats",
                sql: "status IN ('Taken', 'Left', 'Removed', 'Blocked', 'Released')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_status",
                schema: "matches",
                table: "seats");

            migrationBuilder.AddCheckConstraint(
                name: "ck_status",
                schema: "matches",
                table: "seats",
                sql: "status IN ('Taken', 'Left', 'Removed', 'Released')");
        }
    }
}
