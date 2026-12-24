using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Settings.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "settings");

            migrationBuilder.CreateTable(
                name: "versions",
                schema: "settings",
                columns: table => new
                {
                    version = table.Column<int>(type: "integer", nullable: false),
                    free_cancellation_hours = table.Column<int>(type: "integer", nullable: false),
                    active_match_limit = table.Column<int>(type: "integer", nullable: false),
                    hold_minutes = table.Column<int>(type: "integer", nullable: false),
                    min_lead_minutes = table.Column<int>(type: "integer", nullable: false),
                    entry_opens_minutes = table.Column<int>(type: "integer", nullable: false),
                    second_captain_hours = table.Column<int>(type: "integer", nullable: false),
                    no_result_hours = table.Column<int>(type: "integer", nullable: false),
                    auto_block_no_shows = table.Column<int>(type: "integer", nullable: false),
                    changed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_versions", x => x.version);
                    table.CheckConstraint("ck_active_match_limit", "active_match_limit BETWEEN 1 AND 10");
                    table.CheckConstraint("ck_auto_block_no_shows", "auto_block_no_shows BETWEEN 1 AND 20");
                    table.CheckConstraint("ck_changed_by", "(version = 1) = (changed_by IS NULL)");
                    table.CheckConstraint("ck_entry_opens_minutes", "entry_opens_minutes BETWEEN 10 AND 120");
                    table.CheckConstraint("ck_free_cancellation_hours", "free_cancellation_hours BETWEEN 0 AND 168");
                    table.CheckConstraint("ck_hold_minutes", "hold_minutes BETWEEN 5 AND 30");
                    table.CheckConstraint("ck_min_lead_minutes", "min_lead_minutes BETWEEN 45 AND 1440");
                    table.CheckConstraint("ck_no_result_hours", "no_result_hours BETWEEN 24 AND 168");
                    table.CheckConstraint("ck_second_captain_hours", "second_captain_hours BETWEEN 1 AND 72");
                });

            migrationBuilder.InsertData(
                schema: "settings",
                table: "versions",
                columns: new[] { "version", "active_match_limit", "auto_block_no_shows", "changed_at", "changed_by", "entry_opens_minutes", "free_cancellation_hours", "hold_minutes", "min_lead_minutes", "no_result_hours", "second_captain_hours" },
                values: new object[] { 1, 2, 3, new DateTimeOffset(new DateTime(2026, 12, 24, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 30, 24, 10, 60, 72, 24 });

            migrationBuilder.Sql("""
                CREATE FUNCTION settings.refuse_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'settings.versions is append-only' USING ERRCODE = 'restrict_violation';
                END $$;

                CREATE TRIGGER tr_versions_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON settings.versions
                    FOR EACH STATEMENT EXECUTE FUNCTION settings.refuse_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "versions",
                schema: "settings");

            migrationBuilder.Sql("DROP FUNCTION settings.refuse_change();");
        }
    }
}
