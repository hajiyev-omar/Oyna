using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Players.Data.Migrations
{
    /// <inheritdoc />
    public partial class MatchRating : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_kind",
                schema: "players",
                table: "rating_changes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_shape",
                schema: "players",
                table: "rating_changes");

            migrationBuilder.AddColumn<bool>(
                name: "was_new",
                schema: "players",
                table: "rating_changes",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            // Lines written before: new until the 10th rated match. The log is append-only, so its trigger rests meanwhile.
            migrationBuilder.Sql("""
                ALTER TABLE players.rating_changes ALTER COLUMN was_new DROP DEFAULT;
                ALTER TABLE players.rating_changes DISABLE TRIGGER tr_rating_changes_append_only;
                UPDATE players.rating_changes c SET was_new = false
                FROM (SELECT id, row_number() OVER (PARTITION BY player_id ORDER BY id) AS no
                      FROM players.rating_changes WHERE kind = 'Match') m
                WHERE m.id = c.id AND m.no > 10;
                ALTER TABLE players.rating_changes ENABLE TRIGGER tr_rating_changes_append_only;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "ck_kind",
                schema: "players",
                table: "rating_changes",
                sql: "kind IN ('Start', 'Match', 'LateLeave', 'NoShow')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_shape",
                schema: "players",
                table: "rating_changes",
                sql: "CASE kind WHEN 'Start' THEN match_id IS NULL AND k_factor IS NULL AND delta = 0 AND was_new\nWHEN 'Match' THEN match_id IS NOT NULL AND k_factor IS NOT NULL AND abs(delta) <= k_factor\nELSE match_id IS NOT NULL AND k_factor IS NULL AND delta < 0 END");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_kind",
                schema: "players",
                table: "rating_changes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_shape",
                schema: "players",
                table: "rating_changes");

            migrationBuilder.DropColumn(
                name: "was_new",
                schema: "players",
                table: "rating_changes");

            migrationBuilder.AddCheckConstraint(
                name: "ck_kind",
                schema: "players",
                table: "rating_changes",
                sql: "kind IN ('Start', 'Match')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_shape",
                schema: "players",
                table: "rating_changes",
                sql: "CASE kind WHEN 'Start' THEN match_id IS NULL AND k_factor IS NULL AND delta = 0\nELSE match_id IS NOT NULL AND k_factor IS NOT NULL AND abs(delta) <= k_factor END");
        }
    }
}
