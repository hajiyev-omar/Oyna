using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Access.Data.Migrations
{
    /// <inheritdoc />
    public partial class EntriesOfPlayer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_check_ins_player_id",
                schema: "access",
                table: "check_ins",
                column: "player_id",
                filter: "status = 'Confirmed'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_check_ins_player_id",
                schema: "access",
                table: "check_ins");
        }
    }
}
