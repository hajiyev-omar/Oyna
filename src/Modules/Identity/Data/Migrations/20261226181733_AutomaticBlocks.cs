using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Identity.Data.Migrations
{
    /// <inheritdoc />
    public partial class AutomaticBlocks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "block_no_shows",
                schema: "identity",
                table: "users",
                type: "integer",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "admin_id",
                schema: "identity",
                table: "admin_actions",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddCheckConstraint(
                name: "ck_admin",
                schema: "identity",
                table: "admin_actions",
                sql: "admin_id IS NOT NULL OR action = 'Blocked'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_admin",
                schema: "identity",
                table: "admin_actions");

            migrationBuilder.DropColumn(
                name: "block_no_shows",
                schema: "identity",
                table: "users");

            migrationBuilder.AlterColumn<Guid>(
                name: "admin_id",
                schema: "identity",
                table: "admin_actions",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
