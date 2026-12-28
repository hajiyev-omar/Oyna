using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace Championships.Data.Migrations
{
    /// <inheritdoc />
    public partial class Games : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_action",
                schema: "championships",
                table: "admin_actions");

            migrationBuilder.AddColumn<Guid>(
                name: "second_team_id",
                schema: "championships",
                table: "championships",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "third_team_id",
                schema: "championships",
                table: "championships",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "winner_team_id",
                schema: "championships",
                table: "championships",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "game_id",
                schema: "championships",
                table: "admin_actions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "games",
                schema: "championships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    championship_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    stage = table.Column<string>(type: "text", nullable: false),
                    group_no = table.Column<int>(type: "integer", nullable: true),
                    round = table.Column<int>(type: "integer", nullable: true),
                    application_a = table.Column<Guid>(type: "uuid", nullable: true),
                    application_b = table.Column<Guid>(type: "uuid", nullable: true),
                    from_a = table.Column<string>(type: "text", nullable: true),
                    from_b = table.Column<string>(type: "text", nullable: true),
                    pending_by = table.Column<Guid>(type: "uuid", nullable: true),
                    request_no = table.Column<long>(type: "bigint", nullable: false),
                    slot_problem = table.Column<string>(type: "text", nullable: true),
                    result_kind = table.Column<string>(type: "text", nullable: true),
                    result_score_a = table.Column<int>(type: "integer", nullable: true),
                    result_score_b = table.Column<int>(type: "integer", nullable: true),
                    result_penalties_a = table.Column<int>(type: "integer", nullable: true),
                    result_penalties_b = table.Column<int>(type: "integer", nullable: true),
                    result_no = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    pending_complex_name = table.Column<string>(type: "text", nullable: true),
                    pending_ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    pending_field_id = table.Column<Guid>(type: "uuid", nullable: true),
                    pending_field_name = table.Column<string>(type: "text", nullable: true),
                    pending_starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    slot_complex_name = table.Column<string>(type: "text", nullable: true),
                    slot_ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    slot_field_id = table.Column<Guid>(type: "uuid", nullable: true),
                    slot_field_name = table.Column<string>(type: "text", nullable: true),
                    slot_starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_games", x => x.id);
                    table.CheckConstraint("ck_group", "num_nonnulls(group_no, round) = CASE stage WHEN 'Group' THEN 2 ELSE 0 END");
                    table.CheckConstraint("ck_numbers", "number > 0 AND request_no >= 0 AND result_no >= 0");
                    table.CheckConstraint("ck_penalties", "CASE WHEN stage <> 'Group' AND result_score_a = result_score_b\n     THEN num_nulls(result_penalties_a, result_penalties_b) = 0 AND result_penalties_a <> result_penalties_b\n     ELSE num_nonnulls(result_penalties_a, result_penalties_b) = 0 END");
                    table.CheckConstraint("ck_pending", "num_nulls(pending_field_id, pending_field_name, pending_complex_name, pending_starts_at, pending_ends_at, pending_by) IN (0, 6)\nAND pending_starts_at < pending_ends_at");
                    table.CheckConstraint("ck_result", "CASE WHEN result_kind IS NULL THEN num_nonnulls(result_score_a, result_score_b, result_penalties_a, result_penalties_b) = 0\n     WHEN num_nulls(application_a, application_b, result_score_a, result_score_b) > 0 OR pending_by IS NOT NULL THEN false\n     WHEN result_kind = 'Technical' THEN result_score_a + result_score_b = 3 AND result_score_a * result_score_b = 0\n          AND num_nonnulls(result_penalties_a, result_penalties_b) = 0\n     WHEN result_kind = 'Played' THEN result_score_a BETWEEN 0 AND 99 AND result_score_b BETWEEN 0 AND 99\n     ELSE false END");
                    table.CheckConstraint("ck_slot", "num_nulls(slot_field_id, slot_field_name, slot_complex_name, slot_starts_at, slot_ends_at) IN (0, 5) AND slot_starts_at < slot_ends_at");
                    table.CheckConstraint("ck_slot_problem", "slot_problem IN ('SlotTaken', 'FieldNotSuitable', 'OutsideOpeningHours', 'TooFarAhead', 'TeamBusy')");
                    table.CheckConstraint("ck_stage", "stage IN ('Group', 'RoundOf32', 'RoundOf16', 'QuarterFinal', 'SemiFinal', 'ThirdPlace', 'Final')");
                    table.CheckConstraint("ck_teams", "application_a <> application_b AND (stage <> 'Group' OR num_nonnulls(application_a, application_b) = 2)");
                    table.ForeignKey(
                        name: "fk_games_applications_application_a_championship_id",
                        columns: x => new { x.application_a, x.championship_id },
                        principalSchema: "championships",
                        principalTable: "applications",
                        principalColumns: new[] { "id", "championship_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_games_applications_application_b_championship_id",
                        columns: x => new { x.application_b, x.championship_id },
                        principalSchema: "championships",
                        principalTable: "applications",
                        principalColumns: new[] { "id", "championship_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_games_championships_championship_id",
                        column: x => x.championship_id,
                        principalSchema: "championships",
                        principalTable: "championships",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "goals",
                schema: "championships",
                columns: table => new
                {
                    game_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_goals", x => new { x.game_id, x.player_id });
                    table.CheckConstraint("ck_count", "count BETWEEN 1 AND 99");
                    table.ForeignKey(
                        name: "fk_goals_games_game_id",
                        column: x => x.game_id,
                        principalSchema: "championships",
                        principalTable: "games",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_goals_squad_players_application_id_player_id",
                        columns: x => new { x.application_id, x.player_id },
                        principalSchema: "championships",
                        principalTable: "squad_players",
                        principalColumns: new[] { "application_id", "player_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "team_times",
                schema: "championships",
                columns: table => new
                {
                    game_id = table.Column<Guid>(type: "uuid", nullable: false),
                    team_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_pending = table.Column<bool>(type: "boolean", nullable: false),
                    championship_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<NpgsqlRange<DateTime>>(type: "tstzrange", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_team_times", x => new { x.game_id, x.team_id, x.is_pending });
                    table.ForeignKey(
                        name: "fk_team_times_games_game_id",
                        column: x => x.game_id,
                        principalSchema: "championships",
                        principalTable: "games",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_game_id",
                schema: "championships",
                table: "admin_actions",
                column: "game_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_action",
                schema: "championships",
                table: "admin_actions",
                sql: "action IN ('DraftCreated', 'DraftDeleted', 'Published', 'Changed', 'RegistrationClosed', 'RegistrationReopened', 'GroupsFormed', 'Finished', 'Cancelled', 'ApplicationApproved', 'ApplicationRejected', 'SlotChanged', 'SlotCleared', 'ResultEntered', 'ResultCorrected', 'ResultRemoved')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_game",
                schema: "championships",
                table: "admin_actions",
                sql: "action = 'Finished' OR (action LIKE 'Slot%' OR action LIKE 'Result%') = (game_id IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_games_application_a_championship_id",
                schema: "championships",
                table: "games",
                columns: new[] { "application_a", "championship_id" });

            migrationBuilder.CreateIndex(
                name: "ix_games_application_b_championship_id",
                schema: "championships",
                table: "games",
                columns: new[] { "application_b", "championship_id" });

            migrationBuilder.CreateIndex(
                name: "ix_games_championship_id_number",
                schema: "championships",
                table: "games",
                columns: new[] { "championship_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_goals_application_id_player_id",
                schema: "championships",
                table: "goals",
                columns: new[] { "application_id", "player_id" });

            migrationBuilder.AddForeignKey(
                name: "fk_admin_actions_games_game_id",
                schema: "championships",
                table: "admin_actions",
                column: "game_id",
                principalSchema: "championships",
                principalTable: "games",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // One team plays one game at a time, also in two championships: both the current time and the one that is asked for. A game may
            // overlap itself, because it can move by half an hour.
            // NOT VALID: championships that were finished before there were games have no winner until the seed step repairs them.
            migrationBuilder.Sql("""
                ALTER TABLE championships.team_times ADD CONSTRAINT ex_team_times_no_overlap
                    EXCLUDE USING gist (team_id WITH =, game_id WITH <>, period WITH &&);
                ALTER TABLE championships.championships ADD CONSTRAINT ck_winner CHECK (
                    CASE WHEN status = 'Finished' THEN num_nulls(winner_team_id, second_team_id, third_team_id) = 0
                         ELSE num_nonnulls(winner_team_id, second_team_id, third_team_id) = 0 END) NOT VALID;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE championships.championships DROP CONSTRAINT ck_winner;");

            migrationBuilder.DropForeignKey(
                name: "fk_admin_actions_games_game_id",
                schema: "championships",
                table: "admin_actions");

            migrationBuilder.DropTable(
                name: "goals",
                schema: "championships");

            migrationBuilder.DropTable(
                name: "team_times",
                schema: "championships");

            migrationBuilder.DropTable(
                name: "games",
                schema: "championships");

            migrationBuilder.DropIndex(
                name: "ix_admin_actions_game_id",
                schema: "championships",
                table: "admin_actions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_action",
                schema: "championships",
                table: "admin_actions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_game",
                schema: "championships",
                table: "admin_actions");

            migrationBuilder.DropColumn(
                name: "second_team_id",
                schema: "championships",
                table: "championships");

            migrationBuilder.DropColumn(
                name: "third_team_id",
                schema: "championships",
                table: "championships");

            migrationBuilder.DropColumn(
                name: "winner_team_id",
                schema: "championships",
                table: "championships");

            migrationBuilder.DropColumn(
                name: "game_id",
                schema: "championships",
                table: "admin_actions");

            migrationBuilder.AddCheckConstraint(
                name: "ck_action",
                schema: "championships",
                table: "admin_actions",
                sql: "action IN ('DraftCreated', 'DraftDeleted', 'Published', 'Changed', 'RegistrationClosed', 'RegistrationReopened', 'GroupsFormed', 'Finished', 'Cancelled', 'ApplicationApproved', 'ApplicationRejected')");
        }
    }
}
