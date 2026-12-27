using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Championships.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialChampionships : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "championships");

            migrationBuilder.CreateTable(
                name: "championships",
                schema: "championships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    name_az = table.Column<string>(type: "text", nullable: true),
                    name_ru = table.Column<string>(type: "text", nullable: true),
                    name_en = table.Column<string>(type: "text", nullable: true),
                    format = table.Column<string>(type: "text", nullable: true),
                    play_system = table.Column<string>(type: "text", nullable: true),
                    places = table.Column<int>(type: "integer", nullable: true),
                    starts_on = table.Column<DateOnly>(type: "date", nullable: true),
                    ends_on = table.Column<DateOnly>(type: "date", nullable: true),
                    registration_until = table.Column<DateOnly>(type: "date", nullable: true),
                    squad_size = table.Column<int>(type: "integer", nullable: true),
                    complex_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    corporate_only = table.Column<bool>(type: "boolean", nullable: false),
                    min_team_rating = table.Column<int>(type: "integer", nullable: true),
                    entry_fee_minor = table.Column<long>(type: "bigint", nullable: true),
                    first_prize_minor = table.Column<long>(type: "bigint", nullable: true),
                    second_prize_minor = table.Column<long>(type: "bigint", nullable: true),
                    third_prize_minor = table.Column<long>(type: "bigint", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    groups_formed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancel_reason = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_championships", x => x.id);
                    table.CheckConstraint("ck_cancelled", "(status = 'Cancelled') = (cancel_reason IS NOT NULL)");
                    table.CheckConstraint("ck_complete", "status = 'Draft' OR (num_nulls(name_az, name_ru, name_en, format, play_system, places, starts_on, ends_on,\n    registration_until, squad_size, published_at) = 0 AND cardinality(complex_ids) > 0)");
                    table.CheckConstraint("ck_days", "status = 'Draft' OR (registration_until < starts_on AND starts_on <= ends_on)");
                    table.CheckConstraint("ck_format", "format IN ('5x5', '6x6', '7x7')");
                    table.CheckConstraint("ck_groups", "CASE WHEN status IN ('Draft', 'Registration') THEN groups_formed_at IS NULL\n     WHEN status IN ('Running', 'Finished') THEN groups_formed_at IS NOT NULL ELSE true END");
                    table.CheckConstraint("ck_money", "least(entry_fee_minor, first_prize_minor, second_prize_minor, third_prize_minor) >= 0");
                    table.CheckConstraint("ck_places", "places BETWEEN 3 AND 32");
                    table.CheckConstraint("ck_play_system", "play_system IN ('GroupsPlayOff', 'PlayOff', 'League')");
                    table.CheckConstraint("ck_squad_size", "squad_size BETWEEN 5 AND 16");
                    table.CheckConstraint("ck_status", "status IN ('Draft', 'Registration', 'Closed', 'Running', 'Finished', 'Cancelled')");
                });

            migrationBuilder.CreateTable(
                name: "requests",
                schema: "championships",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payload_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    status_code = table.Column<int>(type: "integer", nullable: false),
                    response = table.Column<string>(type: "jsonb", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_requests", x => new { x.user_id, x.request_id });
                });

            migrationBuilder.CreateTable(
                name: "applications",
                schema: "championships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    championship_id = table.Column<Guid>(type: "uuid", nullable: false),
                    championship_places = table.Column<int>(type: "integer", nullable: false),
                    team_id = table.Column<Guid>(type: "uuid", nullable: false),
                    captain_id = table.Column<Guid>(type: "uuid", nullable: false),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    place = table.Column<int>(type: "integer", nullable: true),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reject_reason = table.Column<string>(type: "text", nullable: true),
                    draw_order = table.Column<int>(type: "integer", nullable: true),
                    group_no = table.Column<int>(type: "integer", nullable: true),
                    draw_rating = table.Column<int>(type: "integer", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_applications", x => x.id);
                    table.UniqueConstraint("ak_applications_id_championship_id", x => new { x.id, x.championship_id });
                    table.CheckConstraint("ck_approved", "(status = 'Approved') = (place IS NOT NULL)");
                    table.CheckConstraint("ck_decided", "status NOT IN ('Approved', 'Rejected') OR (decided_at IS NOT NULL AND decided_by IS NOT NULL)");
                    table.CheckConstraint("ck_draw", "(draw_order IS NULL OR status = 'Approved') AND (draw_order IS NOT NULL OR num_nonnulls(group_no, draw_rating) = 0)");
                    table.CheckConstraint("ck_place", "place BETWEEN 1 AND championship_places");
                    table.CheckConstraint("ck_rejected", "(status = 'Rejected') = (reject_reason IS NOT NULL)");
                    table.CheckConstraint("ck_status", "status IN ('Waiting', 'Approved', 'Rejected', 'Withdrawn')");
                    table.ForeignKey(
                        name: "fk_applications_championships_championship_id",
                        column: x => x.championship_id,
                        principalSchema: "championships",
                        principalTable: "championships",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "admin_actions",
                schema: "championships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    admin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    championship_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true),
                    details = table.Column<string>(type: "text", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_admin_actions", x => x.id);
                    table.CheckConstraint("ck_action", "action IN ('DraftCreated', 'DraftDeleted', 'Published', 'Changed', 'RegistrationClosed', 'RegistrationReopened', 'GroupsFormed', 'Finished', 'Cancelled', 'ApplicationApproved', 'ApplicationRejected')");
                    table.CheckConstraint("ck_application", "(action IN ('ApplicationApproved', 'ApplicationRejected')) = (application_id IS NOT NULL)");
                    table.CheckConstraint("ck_reason", "(action IN ('Cancelled', 'ApplicationRejected')) = (reason IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_admin_actions_applications_application_id",
                        column: x => x.application_id,
                        principalSchema: "championships",
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "squad_players",
                schema: "championships",
                columns: table => new
                {
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    championship_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_released = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_squad_players", x => new { x.application_id, x.player_id });
                    table.ForeignKey(
                        name: "fk_squad_players_applications_application_id_championship_id",
                        columns: x => new { x.application_id, x.championship_id },
                        principalSchema: "championships",
                        principalTable: "applications",
                        principalColumns: new[] { "id", "championship_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_application_id",
                schema: "championships",
                table: "admin_actions",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_championship_id_at",
                schema: "championships",
                table: "admin_actions",
                columns: new[] { "championship_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ux_applications_draw_order",
                schema: "championships",
                table: "applications",
                columns: new[] { "championship_id", "draw_order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_applications_place",
                schema: "championships",
                table: "applications",
                columns: new[] { "championship_id", "place" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_applications_team",
                schema: "championships",
                table: "applications",
                columns: new[] { "championship_id", "team_id" },
                unique: true,
                filter: "status IN ('Waiting', 'Approved')");

            migrationBuilder.CreateIndex(
                name: "ix_championships_status_starts_on",
                schema: "championships",
                table: "championships",
                columns: new[] { "status", "starts_on" });

            migrationBuilder.CreateIndex(
                name: "ix_squad_players_application_id_championship_id",
                schema: "championships",
                table: "squad_players",
                columns: new[] { "application_id", "championship_id" });

            migrationBuilder.CreateIndex(
                name: "ux_squad_players_one_squad",
                schema: "championships",
                table: "squad_players",
                columns: new[] { "championship_id", "player_id" },
                unique: true,
                filter: "NOT is_released");

            // More than places cannot be approved: with ck_place and ux_applications_place. Not a key of EF, because places is empty in a draft.
            migrationBuilder.Sql("""
                ALTER TABLE championships.championships ADD CONSTRAINT ak_championships_id_places UNIQUE (id, places);
                ALTER TABLE championships.applications ADD CONSTRAINT fk_applications_places
                    FOREIGN KEY (championship_id, championship_places) REFERENCES championships.championships (id, places);

                CREATE FUNCTION championships.refuse_log_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'championships.admin_actions is append-only' USING ERRCODE = 'restrict_violation';
                END $$;

                CREATE TRIGGER tr_admin_actions_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON championships.admin_actions
                    FOR EACH STATEMENT EXECUTE FUNCTION championships.refuse_log_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "admin_actions",
                schema: "championships");

            migrationBuilder.Sql("DROP FUNCTION championships.refuse_log_change();");

            migrationBuilder.DropTable(
                name: "requests",
                schema: "championships");

            migrationBuilder.DropTable(
                name: "squad_players",
                schema: "championships");

            migrationBuilder.DropTable(
                name: "applications",
                schema: "championships");

            migrationBuilder.DropTable(
                name: "championships",
                schema: "championships");
        }
    }
}
