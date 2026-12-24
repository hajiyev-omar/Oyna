using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Players.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialPlayers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "players");

            migrationBuilder.CreateTable(
                name: "players",
                schema: "players",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name_search = table.Column<string>(type: "text", nullable: false),
                    position = table.Column<string>(type: "text", nullable: false),
                    district = table.Column<string>(type: "text", nullable: false),
                    experience = table.Column<string>(type: "text", nullable: false),
                    rating = table.Column<int>(type: "integer", nullable: false),
                    rated_matches = table.Column<int>(type: "integer", nullable: false),
                    selfie_status = table.Column<string>(type: "text", nullable: false),
                    selfie_updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    photo_key = table.Column<string>(type: "text", nullable: true),
                    photo_type = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_players", x => x.id);
                    table.CheckConstraint("ck_experience", "experience IN ('Rare', 'Regular', 'Club')");
                    table.CheckConstraint("ck_photo", "num_nulls(photo_key, photo_type, selfie_updated_at) IN (0, 3)");
                    table.CheckConstraint("ck_position", "position IN ('Goalkeeper', 'Defender', 'Midfielder', 'Forward')");
                    table.CheckConstraint("ck_rated_matches", "rated_matches >= 0");
                    table.CheckConstraint("ck_selfie", "(selfie_status = 'None') = (photo_key IS NULL)");
                    table.CheckConstraint("ck_selfie_status", "selfie_status IN ('None', 'AutoChecked', 'ManualReview', 'Rejected')");
                });

            migrationBuilder.CreateTable(
                name: "friendships",
                schema: "players",
                columns: table => new
                {
                    low_id = table.Column<Guid>(type: "uuid", nullable: false),
                    high_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_friendships", x => new { x.low_id, x.high_id });
                    table.CheckConstraint("ck_accepted_at", "(status = 'Friends') = (accepted_at IS NOT NULL)");
                    table.CheckConstraint("ck_order", "low_id < high_id");
                    table.CheckConstraint("ck_requested_by", "requested_by IN (low_id, high_id)");
                    table.CheckConstraint("ck_status", "status IN ('Pending', 'Friends')");
                    table.ForeignKey(
                        name: "fk_friendships_players_high_id",
                        column: x => x.high_id,
                        principalSchema: "players",
                        principalTable: "players",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_friendships_players_low_id",
                        column: x => x.low_id,
                        principalSchema: "players",
                        principalTable: "players",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rating_changes",
                schema: "players",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    match_id = table.Column<Guid>(type: "uuid", nullable: true),
                    delta = table.Column<int>(type: "integer", nullable: false),
                    rating_after = table.Column<int>(type: "integer", nullable: false),
                    k_factor = table.Column<short>(type: "smallint", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rating_changes", x => x.id);
                    table.CheckConstraint("ck_kind", "kind IN ('Start', 'Match')");
                    table.CheckConstraint("ck_shape", "CASE kind WHEN 'Start' THEN match_id IS NULL AND k_factor IS NULL AND delta = 0\nELSE match_id IS NOT NULL AND k_factor IS NOT NULL AND abs(delta) <= k_factor END");
                    table.ForeignKey(
                        name: "fk_rating_changes_players_player_id",
                        column: x => x.player_id,
                        principalSchema: "players",
                        principalTable: "players",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_friendships_high_id",
                schema: "players",
                table: "friendships",
                column: "high_id");

            migrationBuilder.CreateIndex(
                name: "ix_players_district_rating_id",
                schema: "players",
                table: "players",
                columns: new[] { "district", "rating", "id" },
                descending: new[] { false, true, false });

            migrationBuilder.CreateIndex(
                name: "ix_players_rating_id",
                schema: "players",
                table: "players",
                columns: new[] { "rating", "id" },
                descending: new[] { true, false });

            migrationBuilder.CreateIndex(
                name: "ix_rating_changes_player_id_at",
                schema: "players",
                table: "rating_changes",
                columns: new[] { "player_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_rating_changes_player_id_match_id",
                schema: "players",
                table: "rating_changes",
                columns: new[] { "player_id", "match_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_rating_changes_one_start",
                schema: "players",
                table: "rating_changes",
                column: "player_id",
                unique: true,
                filter: "kind = 'Start'");

            migrationBuilder.Sql("""
                CREATE FUNCTION players.refuse_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'players.rating_changes is append-only' USING ERRCODE = 'restrict_violation';
                END $$;

                CREATE TRIGGER tr_rating_changes_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON players.rating_changes
                    FOR EACH STATEMENT EXECUTE FUNCTION players.refuse_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "friendships",
                schema: "players");

            migrationBuilder.DropTable(
                name: "rating_changes",
                schema: "players");

            migrationBuilder.DropTable(
                name: "players",
                schema: "players");

            migrationBuilder.Sql("DROP FUNCTION players.refuse_change();");
        }
    }
}
