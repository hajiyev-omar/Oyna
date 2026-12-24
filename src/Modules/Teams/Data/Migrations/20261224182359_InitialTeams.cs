using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Teams.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialTeams : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "teams");

            migrationBuilder.CreateTable(
                name: "teams",
                schema: "teams",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name_key = table.Column<string>(type: "text", nullable: false),
                    district = table.Column<string>(type: "text", nullable: false),
                    format = table.Column<string>(type: "text", nullable: false),
                    join_policy = table.Column<string>(type: "text", nullable: false),
                    rating = table.Column<int>(type: "integer", nullable: false),
                    rated_matches = table.Column<int>(type: "integer", nullable: false),
                    logo_key = table.Column<string>(type: "text", nullable: true),
                    logo_type = table.Column<string>(type: "text", nullable: true),
                    logo_updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_teams", x => x.id);
                    table.CheckConstraint("ck_format", "format IN ('5x5', '6x6', '7x7')");
                    table.CheckConstraint("ck_join_policy", "join_policy IN ('ByInvitation', 'ByRequest', 'Everyone')");
                    table.CheckConstraint("ck_logo", "num_nulls(logo_key, logo_type, logo_updated_at) IN (0, 3)");
                    table.CheckConstraint("ck_rated_matches", "rated_matches >= 0");
                });

            migrationBuilder.CreateTable(
                name: "members",
                schema: "teams",
                columns: table => new
                {
                    team_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    place = table.Column<short>(type: "smallint", nullable: false),
                    role = table.Column<string>(type: "text", nullable: false),
                    joined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_members", x => new { x.team_id, x.player_id });
                    table.CheckConstraint("ck_place", "place BETWEEN 1 AND 16");
                    table.CheckConstraint("ck_role", "role IN ('Captain', 'Deputy', 'Player')");
                    table.ForeignKey(
                        name: "fk_members_teams_team_id",
                        column: x => x.team_id,
                        principalSchema: "teams",
                        principalTable: "teams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "open_joins",
                schema: "teams",
                columns: table => new
                {
                    team_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_open_joins", x => new { x.team_id, x.player_id });
                    table.CheckConstraint("ck_created_by", "(kind = 'Request') = (created_by = player_id)");
                    table.CheckConstraint("ck_kind", "kind IN ('Request', 'Invitation')");
                    table.ForeignKey(
                        name: "fk_open_joins_teams_team_id",
                        column: x => x.team_id,
                        principalSchema: "teams",
                        principalTable: "teams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rating_changes",
                schema: "teams",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    team_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    match_id = table.Column<Guid>(type: "uuid", nullable: true),
                    result = table.Column<string>(type: "text", nullable: true),
                    delta = table.Column<int>(type: "integer", nullable: false),
                    rating_after = table.Column<int>(type: "integer", nullable: false),
                    k_factor = table.Column<short>(type: "smallint", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rating_changes", x => x.id);
                    table.CheckConstraint("ck_kind", "kind IN ('Start', 'Match')");
                    table.CheckConstraint("ck_result", "result IN ('Win', 'Draw', 'Loss')");
                    table.CheckConstraint("ck_shape", "CASE kind WHEN 'Start' THEN num_nonnulls(match_id, result, k_factor) = 0 AND delta = 0\nELSE num_nulls(match_id, result, k_factor) = 0 AND abs(delta) <= k_factor END");
                    table.ForeignKey(
                        name: "fk_rating_changes_teams_team_id",
                        column: x => x.team_id,
                        principalSchema: "teams",
                        principalTable: "teams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_members_player_id",
                schema: "teams",
                table: "members",
                column: "player_id");

            migrationBuilder.CreateIndex(
                name: "ix_members_team_id_place",
                schema: "teams",
                table: "members",
                columns: new[] { "team_id", "place" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_members_one_captain",
                schema: "teams",
                table: "members",
                column: "team_id",
                unique: true,
                filter: "role = 'Captain'");

            migrationBuilder.CreateIndex(
                name: "ix_open_joins_player_id",
                schema: "teams",
                table: "open_joins",
                column: "player_id",
                filter: "kind = 'Invitation'");

            migrationBuilder.CreateIndex(
                name: "ix_rating_changes_team_id_at",
                schema: "teams",
                table: "rating_changes",
                columns: new[] { "team_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_rating_changes_team_id_match_id",
                schema: "teams",
                table: "rating_changes",
                columns: new[] { "team_id", "match_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_rating_changes_one_start",
                schema: "teams",
                table: "rating_changes",
                column: "team_id",
                unique: true,
                filter: "kind = 'Start'");

            migrationBuilder.CreateIndex(
                name: "ix_teams_created_by_request_id",
                schema: "teams",
                table: "teams",
                columns: new[] { "created_by", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_teams_district_rating_id",
                schema: "teams",
                table: "teams",
                columns: new[] { "district", "rating", "id" },
                descending: new[] { false, true, false });

            migrationBuilder.CreateIndex(
                name: "ix_teams_rating_id",
                schema: "teams",
                table: "teams",
                columns: new[] { "rating", "id" },
                descending: new[] { true, false });

            migrationBuilder.CreateIndex(
                name: "ux_teams_name",
                schema: "teams",
                table: "teams",
                column: "name_key",
                unique: true);

            migrationBuilder.Sql("""
                CREATE FUNCTION teams.refuse_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'teams.rating_changes is append-only' USING ERRCODE = 'restrict_violation';
                END $$;

                CREATE TRIGGER tr_rating_changes_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON teams.rating_changes
                    FOR EACH STATEMENT EXECUTE FUNCTION teams.refuse_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "members",
                schema: "teams");

            migrationBuilder.DropTable(
                name: "open_joins",
                schema: "teams");

            migrationBuilder.DropTable(
                name: "rating_changes",
                schema: "teams");

            migrationBuilder.DropTable(
                name: "teams",
                schema: "teams");

            migrationBuilder.Sql("DROP FUNCTION teams.refuse_change();");
        }
    }
}
