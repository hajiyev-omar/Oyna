using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fields.Data.Migrations
{
    /// <inheritdoc />
    public partial class Prices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "prices_version",
                schema: "fields",
                table: "fields",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "price_changes",
                schema: "fields",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<Guid>(type: "uuid", nullable: false),
                    changed_by = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    before = table.Column<string>(type: "jsonb", nullable: false),
                    after = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_price_changes", x => x.id);
                    table.ForeignKey(
                        name: "fk_price_changes_fields_field_id",
                        column: x => x.field_id,
                        principalSchema: "fields",
                        principalTable: "fields",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_price_changes_field_id",
                schema: "fields",
                table: "price_changes",
                column: "field_id");

            migrationBuilder.Sql("""
                CREATE FUNCTION fields.refuse_price_log_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'fields.price_changes is append-only' USING ERRCODE = 'restrict_violation';
                END $$;

                CREATE TRIGGER tr_price_changes_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON fields.price_changes
                    FOR EACH STATEMENT EXECUTE FUNCTION fields.refuse_price_log_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "price_changes",
                schema: "fields");

            migrationBuilder.Sql("DROP FUNCTION fields.refuse_price_log_change();");

            migrationBuilder.DropColumn(
                name: "prices_version",
                schema: "fields",
                table: "fields");
        }
    }
}
