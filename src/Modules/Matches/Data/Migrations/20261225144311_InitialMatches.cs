using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace Matches.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialMatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "matches");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "matches",
                schema: "matches",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: false),
                    captain_id = table.Column<Guid>(type: "uuid", nullable: false),
                    capacity = table.Column<int>(type: "integer", nullable: false),
                    access = table.Column<string>(type: "text", nullable: false),
                    rating_min = table.Column<int>(type: "integer", nullable: true),
                    rating_max = table.Column<int>(type: "integer", nullable: true),
                    needed_position = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    cancel_reason = table.Column<string>(type: "text", nullable: true),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    price_minor = table.Column<long>(type: "bigint", nullable: false),
                    field_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_name = table.Column<string>(type: "text", nullable: false),
                    complex_name = table.Column<string>(type: "text", nullable: false),
                    address = table.Column<string>(type: "text", nullable: false),
                    district = table.Column<string>(type: "text", nullable: false),
                    location = table.Column<Point>(type: "geography (point, 4326)", nullable: false),
                    format = table.Column<string>(type: "text", nullable: false),
                    indoor = table.Column<bool>(type: "boolean", nullable: false),
                    gather_deadline = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    free_leave_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    entry_opens_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    second_captain_hours = table.Column<int>(type: "integer", nullable: false),
                    no_result_hours = table.Column<int>(type: "integer", nullable: false),
                    was_full_late = table.Column<bool>(type: "boolean", nullable: false),
                    invite_code = table.Column<string>(type: "text", nullable: false),
                    side_b_captain_id = table.Column<Guid>(type: "uuid", nullable: true),
                    split_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_matches", x => x.id);
                    table.UniqueConstraint("ak_matches_id_capacity", x => new { x.id, x.capacity });
                    table.CheckConstraint("ck_access", "access IN ('Closed', 'Open', 'OpenByRequest')");
                    table.CheckConstraint("ck_cancel_reason", "(status = 'Cancelled') = (cancel_reason IS NOT NULL)");
                    table.CheckConstraint("ck_cancel_reason_value", "cancel_reason IN ('ByCaptain', 'NotGathered', 'ByOwner', 'ByAdmin', 'HoldExpired')");
                    table.CheckConstraint("ck_capacity", "capacity BETWEEN 2 AND 30");
                    table.CheckConstraint("ck_closed", "access <> 'Closed' OR num_nonnulls(rating_min, needed_position) = 0");
                    table.CheckConstraint("ck_gather_deadline", "gather_deadline < starts_at");
                    table.CheckConstraint("ck_needed_position", "needed_position IN ('Goalkeeper', 'Defender', 'Midfielder', 'Forward')");
                    table.CheckConstraint("ck_period", "starts_at < ends_at");
                    table.CheckConstraint("ck_price", "price_minor >= 0");
                    table.CheckConstraint("ck_rating_range", "num_nonnulls(rating_min, rating_max) <> 1 AND rating_min <= rating_max");
                    table.CheckConstraint("ck_status", "status IN ('Active', 'Finished', 'Cancelled')");
                });

            migrationBuilder.CreateTable(
                name: "requests",
                schema: "matches",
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
                name: "open_joins",
                schema: "matches",
                columns: table => new
                {
                    match_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    is_closed = table.Column<bool>(type: "boolean", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_open_joins", x => new { x.match_id, x.player_id });
                    table.CheckConstraint("ck_closed", "NOT is_closed OR kind = 'Request'");
                    table.CheckConstraint("ck_created_by", "(kind = 'Request') = (created_by = player_id)");
                    table.CheckConstraint("ck_kind", "kind IN ('Request', 'Invitation')");
                    table.ForeignKey(
                        name: "fk_open_joins_matches_match_id",
                        column: x => x.match_id,
                        principalSchema: "matches",
                        principalTable: "matches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "seats",
                schema: "matches",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    match_id = table.Column<Guid>(type: "uuid", nullable: false),
                    match_capacity = table.Column<int>(type: "integer", nullable: false),
                    seat_no = table.Column<int>(type: "integer", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    source = table.Column<string>(type: "text", nullable: false),
                    was_new = table.Column<bool>(type: "boolean", nullable: false),
                    side = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_late = table.Column<bool>(type: "boolean", nullable: false),
                    replaced_by_seat_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_seats", x => x.id);
                    table.CheckConstraint("ck_ended", "(status = 'Taken') = (ended_at IS NULL)");
                    table.CheckConstraint("ck_late", "(NOT is_late OR status = 'Left') AND (replaced_by_seat_id IS NULL OR is_late)");
                    table.CheckConstraint("ck_seat_no", "seat_no BETWEEN 1 AND match_capacity");
                    table.CheckConstraint("ck_side", "side IN ('A', 'B')");
                    table.CheckConstraint("ck_source", "source IN ('Captain', 'Join', 'Request', 'Invite', 'WrittenIn')");
                    table.CheckConstraint("ck_status", "status IN ('Taken', 'Left', 'Removed', 'Released')");
                    table.ForeignKey(
                        name: "fk_seats_matches_match_id_match_capacity",
                        columns: x => new { x.match_id, x.match_capacity },
                        principalSchema: "matches",
                        principalTable: "matches",
                        principalColumns: new[] { "id", "capacity" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_seats_seats_replaced_by_seat_id",
                        column: x => x.replaced_by_seat_id,
                        principalSchema: "matches",
                        principalTable: "seats",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_matches_invite_code",
                schema: "matches",
                table: "matches",
                column: "invite_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_matches_starts_at_id",
                schema: "matches",
                table: "matches",
                columns: new[] { "starts_at", "id" },
                filter: "status = 'Active' AND access <> 'Closed'");

            migrationBuilder.CreateIndex(
                name: "ux_matches_booking",
                schema: "matches",
                table: "matches",
                column: "booking_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_open_joins_player_id",
                schema: "matches",
                table: "open_joins",
                column: "player_id");

            migrationBuilder.CreateIndex(
                name: "ix_seats_match_id_match_capacity",
                schema: "matches",
                table: "seats",
                columns: new[] { "match_id", "match_capacity" });

            migrationBuilder.CreateIndex(
                name: "ix_seats_player_id",
                schema: "matches",
                table: "seats",
                column: "player_id");

            migrationBuilder.CreateIndex(
                name: "ix_seats_replaced_by_seat_id",
                schema: "matches",
                table: "seats",
                column: "replaced_by_seat_id");

            migrationBuilder.CreateIndex(
                name: "ux_seats_player",
                schema: "matches",
                table: "seats",
                columns: new[] { "match_id", "player_id" },
                unique: true,
                filter: "status = 'Taken'");

            migrationBuilder.CreateIndex(
                name: "ux_seats_taken",
                schema: "matches",
                table: "seats",
                columns: new[] { "match_id", "seat_no" },
                unique: true,
                filter: "status = 'Taken'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "open_joins",
                schema: "matches");

            migrationBuilder.DropTable(
                name: "requests",
                schema: "matches");

            migrationBuilder.DropTable(
                name: "seats",
                schema: "matches");

            migrationBuilder.DropTable(
                name: "matches",
                schema: "matches");
        }
    }
}
