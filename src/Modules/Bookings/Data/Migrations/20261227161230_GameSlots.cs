using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class GameSlots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_kind",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.CreateTable(
                name: "game_slots",
                schema: "bookings",
                columns: table => new
                {
                    game_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_no = table.Column<long>(type: "bigint", nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_game_slots", x => x.game_id);
                    table.CheckConstraint("ck_request_no", "request_no >= 0");
                    table.ForeignKey(
                        name: "fk_game_slots_bookings_booking_id",
                        column: x => x.booking_id,
                        principalSchema: "bookings",
                        principalTable: "bookings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_kind",
                schema: "bookings",
                table: "bookings",
                sql: "kind IN ('Match', 'OwnerBlock', 'Championship')");

            migrationBuilder.CreateIndex(
                name: "ix_game_slots_booking_id",
                schema: "bookings",
                table: "game_slots",
                column: "booking_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "game_slots",
                schema: "bookings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_kind",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.AddCheckConstraint(
                name: "ck_kind",
                schema: "bookings",
                table: "bookings",
                sql: "kind IN ('Match', 'OwnerBlock')");
        }
    }
}
