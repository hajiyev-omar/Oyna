using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Access.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "access");

            migrationBuilder.CreateTable(
                name: "no_shows",
                schema: "access",
                columns: table => new
                {
                    match_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    voided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    block_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_no_shows", x => new { x.match_id, x.player_id });
                });

            migrationBuilder.CreateTable(
                name: "requests",
                schema: "access",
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
                name: "staff",
                schema: "access",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    complex_id = table.Column<Guid>(type: "uuid", nullable: false),
                    phone = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    role = table.Column<string>(type: "text", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_active_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff", x => x.id);
                    table.CheckConstraint("ck_role", "role IN ('Scanner', 'Manager')");
                });

            migrationBuilder.CreateTable(
                name: "tickets",
                schema: "access",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    seat_id = table.Column<Guid>(type: "uuid", nullable: false),
                    match_id = table.Column<Guid>(type: "uuid", nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<Guid>(type: "uuid", nullable: false),
                    complex_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    valid_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    key_id = table.Column<short>(type: "smallint", nullable: true),
                    revoke_reason = table.Column<string>(type: "text", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tickets", x => x.id);
                    table.CheckConstraint("ck_revoke_reason", "revoke_reason IN ('Left', 'Removed', 'Blocked', 'Cancelled')");
                    table.CheckConstraint("ck_revoked", "(status = 'Revoked') = (revoked_at IS NOT NULL) AND (status = 'Revoked') = (revoke_reason IS NOT NULL)");
                    table.CheckConstraint("ck_status", "status IN ('Pending', 'Issued', 'Revoked')");
                    table.CheckConstraint("ck_ticket_key", "CASE status WHEN 'Issued' THEN key_id IS NOT NULL WHEN 'Pending' THEN key_id IS NULL ELSE true END");
                    table.CheckConstraint("ck_validity", "valid_from < valid_until");
                });

            migrationBuilder.CreateTable(
                name: "staff_actions",
                schema: "access",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    staff_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_actions", x => x.id);
                    table.CheckConstraint("ck_action", "action IN ('Added', 'Removed')");
                    table.ForeignKey(
                        name: "fk_staff_actions_staff_staff_id",
                        column: x => x.staff_id,
                        principalSchema: "access",
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "check_ins",
                schema: "access",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    match_id = table.Column<Guid>(type: "uuid", nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: false),
                    complex_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: true),
                    method = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    is_repeat = table.Column<bool>(type: "boolean", nullable: false),
                    is_offline = table.Column<bool>(type: "boolean", nullable: false),
                    manual_reason = table.Column<string>(type: "text", nullable: true),
                    comment = table.Column<string>(type: "text", nullable: true),
                    staff_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scanned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_check_ins", x => x.id);
                    table.CheckConstraint("ck_comment", "manual_reason IS DISTINCT FROM 'Other' OR (comment IS NOT NULL AND char_length(comment) >= 5)");
                    table.CheckConstraint("ck_decided", "(status = 'Scanned') = (decided_at IS NULL)");
                    table.CheckConstraint("ck_manual_reason", "(method = 'Manual') = (manual_reason IS NOT NULL)");
                    table.CheckConstraint("ck_manual_reason_value", "manual_reason IN ('PhoneOff', 'NoPhone', 'CodeNotRead', 'Other')");
                    table.CheckConstraint("ck_method", "method IN ('Qr', 'Manual')");
                    table.CheckConstraint("ck_qr_has_ticket", "(method = 'Qr') = (ticket_id IS NOT NULL)");
                    table.CheckConstraint("ck_status", "status IN ('Scanned', 'Confirmed', 'Rejected')");
                    table.ForeignKey(
                        name: "fk_check_ins_staff_staff_id",
                        column: x => x.staff_id,
                        principalSchema: "access",
                        principalTable: "staff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_check_ins_tickets_ticket_id",
                        column: x => x.ticket_id,
                        principalSchema: "access",
                        principalTable: "tickets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_check_ins_match_id",
                schema: "access",
                table: "check_ins",
                column: "match_id");

            migrationBuilder.CreateIndex(
                name: "ix_check_ins_staff_id_decided_at",
                schema: "access",
                table: "check_ins",
                columns: new[] { "staff_id", "decided_at" });

            migrationBuilder.CreateIndex(
                name: "ix_check_ins_ticket_id",
                schema: "access",
                table: "check_ins",
                column: "ticket_id");

            migrationBuilder.CreateIndex(
                name: "ux_check_ins_one_entry",
                schema: "access",
                table: "check_ins",
                columns: new[] { "booking_id", "player_id" },
                unique: true,
                filter: "status = 'Confirmed' AND NOT is_repeat");

            migrationBuilder.CreateIndex(
                name: "ix_no_shows_player_id_starts_at",
                schema: "access",
                table: "no_shows",
                columns: new[] { "player_id", "starts_at" });

            migrationBuilder.CreateIndex(
                name: "ix_staff_phone",
                schema: "access",
                table: "staff",
                column: "phone",
                filter: "removed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_staff_user_id",
                schema: "access",
                table: "staff",
                column: "user_id",
                filter: "removed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_staff_active",
                schema: "access",
                table: "staff",
                columns: new[] { "complex_id", "phone" },
                unique: true,
                filter: "removed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_staff_actions_staff_id",
                schema: "access",
                table: "staff_actions",
                column: "staff_id");

            migrationBuilder.CreateIndex(
                name: "ix_tickets_complex_id_starts_at",
                schema: "access",
                table: "tickets",
                columns: new[] { "complex_id", "starts_at" });

            migrationBuilder.CreateIndex(
                name: "ix_tickets_match_id_player_id",
                schema: "access",
                table: "tickets",
                columns: new[] { "match_id", "player_id" });

            migrationBuilder.CreateIndex(
                name: "ix_tickets_player_id",
                schema: "access",
                table: "tickets",
                column: "player_id",
                filter: "status = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "ix_tickets_seat_id",
                schema: "access",
                table: "tickets",
                column: "seat_id",
                unique: true);

            migrationBuilder.Sql("""
                CREATE FUNCTION access.refuse_log_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'access.staff_actions is append-only' USING ERRCODE = 'restrict_violation';
                END $$;

                CREATE TRIGGER tr_staff_actions_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON access.staff_actions
                    FOR EACH STATEMENT EXECUTE FUNCTION access.refuse_log_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "staff_actions",
                schema: "access");

            migrationBuilder.Sql("DROP FUNCTION access.refuse_log_change();");

            migrationBuilder.DropTable(
                name: "check_ins",
                schema: "access");

            migrationBuilder.DropTable(
                name: "no_shows",
                schema: "access");

            migrationBuilder.DropTable(
                name: "requests",
                schema: "access");

            migrationBuilder.DropTable(
                name: "tickets",
                schema: "access");

            migrationBuilder.DropTable(
                name: "staff",
                schema: "access");
        }
    }
}
