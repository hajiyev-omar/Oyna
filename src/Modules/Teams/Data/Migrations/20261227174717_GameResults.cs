using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Teams.Data.Migrations
{
    /// <inheritdoc />
    public partial class GameResults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_rating_changes_team_id_match_id",
                schema: "teams",
                table: "rating_changes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_kind",
                schema: "teams",
                table: "rating_changes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_shape",
                schema: "teams",
                table: "rating_changes");

            migrationBuilder.AddColumn<Guid>(
                name: "opponent_id",
                schema: "teams",
                table: "rating_changes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "opponent_rating",
                schema: "teams",
                table: "rating_changes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "rating_before",
                schema: "teams",
                table: "rating_changes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "result_no",
                schema: "teams",
                table: "rating_changes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "ix_rating_changes_team_id_match_id_result_no",
                schema: "teams",
                table: "rating_changes",
                columns: new[] { "team_id", "match_id", "result_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_rating_changes_one_match",
                schema: "teams",
                table: "rating_changes",
                columns: new[] { "team_id", "match_id" },
                unique: true,
                filter: "kind = 'Match'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_kind",
                schema: "teams",
                table: "rating_changes",
                sql: "kind IN ('Start', 'Match', 'Correction')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_shape",
                schema: "teams",
                table: "rating_changes",
                sql: "CASE kind WHEN 'Start' THEN num_nonnulls(match_id, result, k_factor) = 0 AND delta = 0\nWHEN 'Match' THEN num_nulls(match_id, result, k_factor) = 0 AND abs(delta) <= k_factor\nELSE match_id IS NOT NULL AND num_nulls(result, k_factor) IN (0, 2) END");

            migrationBuilder.AddCheckConstraint(
                name: "ck_snapshot",
                schema: "teams",
                table: "rating_changes",
                sql: "num_nulls(rating_before, opponent_id, opponent_rating) IN (0, 3) AND (rating_before IS NULL OR k_factor IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_rating_changes_team_id_match_id_result_no",
                schema: "teams",
                table: "rating_changes");

            migrationBuilder.DropIndex(
                name: "ux_rating_changes_one_match",
                schema: "teams",
                table: "rating_changes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_kind",
                schema: "teams",
                table: "rating_changes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_shape",
                schema: "teams",
                table: "rating_changes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_snapshot",
                schema: "teams",
                table: "rating_changes");

            migrationBuilder.DropColumn(
                name: "opponent_id",
                schema: "teams",
                table: "rating_changes");

            migrationBuilder.DropColumn(
                name: "opponent_rating",
                schema: "teams",
                table: "rating_changes");

            migrationBuilder.DropColumn(
                name: "rating_before",
                schema: "teams",
                table: "rating_changes");

            migrationBuilder.DropColumn(
                name: "result_no",
                schema: "teams",
                table: "rating_changes");

            migrationBuilder.CreateIndex(
                name: "ix_rating_changes_team_id_match_id",
                schema: "teams",
                table: "rating_changes",
                columns: new[] { "team_id", "match_id" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_kind",
                schema: "teams",
                table: "rating_changes",
                sql: "kind IN ('Start', 'Match')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_shape",
                schema: "teams",
                table: "rating_changes",
                sql: "CASE kind WHEN 'Start' THEN num_nonnulls(match_id, result, k_factor) = 0 AND delta = 0\nELSE num_nulls(match_id, result, k_factor) = 0 AND abs(delta) <= k_factor END");
        }
    }
}
