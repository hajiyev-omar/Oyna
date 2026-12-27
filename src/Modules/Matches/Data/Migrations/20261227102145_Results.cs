using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Matches.Data.Migrations
{
    /// <inheritdoc />
    public partial class Results : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "disputes",
                schema: "matches",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    match_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    opened_by = table.Column<Guid>(type: "uuid", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    first_player_id = table.Column<Guid>(type: "uuid", nullable: true),
                    first_score_a = table.Column<int>(type: "integer", nullable: true),
                    first_score_b = table.Column<int>(type: "integer", nullable: true),
                    first_text = table.Column<string>(type: "text", nullable: true),
                    second_player_id = table.Column<Guid>(type: "uuid", nullable: true),
                    second_score_a = table.Column<int>(type: "integer", nullable: true),
                    second_score_b = table.Column<int>(type: "integer", nullable: true),
                    second_text = table.Column<string>(type: "text", nullable: true),
                    asked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision = table.Column<string>(type: "text", nullable: true),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_disputes", x => x.id);
                    table.CheckConstraint("ck_decided", "num_nonnulls(decision, decided_by, decided_at, reason) IN (0, 4)");
                    table.CheckConstraint("ck_decision", "decision = 'NoResult' OR CASE kind WHEN 'Score' THEN decision IN ('ScoreA', 'ScoreB') ELSE decision = 'Rejected' END");
                    table.CheckConstraint("ck_kind", "kind IN ('Score', 'Person')");
                    table.CheckConstraint("ck_parties", "CASE kind WHEN 'Score' THEN num_nonnulls(first_player_id, second_player_id) > 0 AND opened_by IN (first_player_id, second_player_id) ELSE first_player_id = opened_by AND second_player_id IS NOT NULL AND second_player_id <> opened_by END");
                    table.CheckConstraint("ck_scores", "num_nonnulls(first_score_a, first_score_b, second_score_a, second_score_b) = CASE kind WHEN 'Score' THEN 4 ELSE 0 END");
                    table.ForeignKey(
                        name: "fk_disputes_matches_match_id",
                        column: x => x.match_id,
                        principalSchema: "matches",
                        principalTable: "matches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "results",
                schema: "matches",
                columns: table => new
                {
                    match_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    source = table.Column<string>(type: "text", nullable: true),
                    score_a = table.Column<int>(type: "integer", nullable: true),
                    score_b = table.Column<int>(type: "integer", nullable: true),
                    no_result_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    answer_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    dispute_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    rating_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finalized_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_results", x => x.match_id);
                    table.CheckConstraint("ck_answer_until", "status <> 'OneSubmitted' OR answer_until IS NOT NULL");
                    table.CheckConstraint("ck_final", "(status = 'Final') = (finalized_at IS NOT NULL)");
                    table.CheckConstraint("ck_rating_at", "(status IN ('Accepted', 'Final')) = (rating_at IS NOT NULL)");
                    table.CheckConstraint("ck_score", "num_nonnulls(score_a, score_b) = CASE WHEN source IS NULL OR source = 'NoResult' THEN 0 ELSE 2 END");
                    table.CheckConstraint("ck_source", "(status IN ('Accepted', 'Final')) = (source IS NOT NULL)");
                    table.CheckConstraint("ck_source_value", "source IN ('Agreed', 'Timeout', 'Admin', 'NoResult')");
                    table.CheckConstraint("ck_status", "status IN ('AwaitingScores', 'OneSubmitted', 'Disputed', 'Accepted', 'Final')");
                    table.ForeignKey(
                        name: "fk_results_matches_match_id",
                        column: x => x.match_id,
                        principalSchema: "matches",
                        principalTable: "matches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "score_reports",
                schema: "matches",
                columns: table => new
                {
                    match_id = table.Column<Guid>(type: "uuid", nullable: false),
                    side = table.Column<string>(type: "text", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    score_a = table.Column<int>(type: "integer", nullable: false),
                    score_b = table.Column<int>(type: "integer", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_score_reports", x => new { x.match_id, x.side });
                    table.CheckConstraint("ck_score", "score_a BETWEEN 0 AND 99 AND score_b BETWEEN 0 AND 99");
                    table.CheckConstraint("ck_side", "side IN ('A', 'B')");
                    table.ForeignKey(
                        name: "fk_score_reports_matches_match_id",
                        column: x => x.match_id,
                        principalSchema: "matches",
                        principalTable: "matches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_disputes_number",
                schema: "matches",
                table: "disputes",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_disputes_opened_at_id",
                schema: "matches",
                table: "disputes",
                columns: new[] { "opened_at", "id" },
                filter: "decision IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_disputes_second_player_id",
                schema: "matches",
                table: "disputes",
                column: "second_player_id");

            migrationBuilder.CreateIndex(
                name: "ux_disputes_person",
                schema: "matches",
                table: "disputes",
                columns: new[] { "match_id", "second_player_id" },
                unique: true,
                filter: "kind = 'Person'");

            migrationBuilder.CreateIndex(
                name: "ux_disputes_score",
                schema: "matches",
                table: "disputes",
                column: "match_id",
                unique: true,
                filter: "kind = 'Score'");

            // Matches that were over before scores existed: no result, and nobody waits for one. No event, so no penalties.
            migrationBuilder.Sql("""
                INSERT INTO matches.results (match_id, status, source, no_result_at, rating_at, finalized_at)
                SELECT id, 'Final', 'NoResult', ends_at + make_interval(hours => no_result_hours), ends_at, ends_at
                FROM matches.matches WHERE status = 'Finished';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "disputes",
                schema: "matches");

            migrationBuilder.DropTable(
                name: "results",
                schema: "matches");

            migrationBuilder.DropTable(
                name: "score_reports",
                schema: "matches");
        }
    }
}
