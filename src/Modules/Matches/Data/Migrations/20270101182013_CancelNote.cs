using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Matches.Data.Migrations
{
    /// <inheritdoc />
    public partial class CancelNote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "cancel_note",
                schema: "matches",
                table: "matches",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "closing_reason",
                schema: "matches",
                table: "matches",
                type: "text",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_cancel_note",
                schema: "matches",
                table: "matches",
                sql: "status = 'Cancelled' OR num_nonnulls(cancel_note, closing_reason) = 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_closing_reason",
                schema: "matches",
                table: "matches",
                sql: "closing_reason IN ('Repair', 'OwnUse', 'Other') AND (closing_reason IS NULL OR cancel_reason = 'ByOwner')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_cancel_note",
                schema: "matches",
                table: "matches");

            migrationBuilder.DropCheckConstraint(
                name: "ck_closing_reason",
                schema: "matches",
                table: "matches");

            migrationBuilder.DropColumn(
                name: "cancel_note",
                schema: "matches",
                table: "matches");

            migrationBuilder.DropColumn(
                name: "closing_reason",
                schema: "matches",
                table: "matches");
        }
    }
}
