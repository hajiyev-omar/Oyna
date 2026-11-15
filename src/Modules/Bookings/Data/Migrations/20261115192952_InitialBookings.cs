using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace Bookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialBookings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "bookings");

            migrationBuilder.CreateTable(
                name: "bookings",
                schema: "bookings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    held_by = table.Column<Guid>(type: "uuid", nullable: true),
                    period = table.Column<NpgsqlRange<DateTime>>(type: "tstzrange", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    cancel_reason = table.Column<string>(type: "text", nullable: true),
                    price_minor = table.Column<long>(type: "bigint", nullable: false),
                    commission_bps = table.Column<int>(type: "integer", nullable: false),
                    hold_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    collection_deadline = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    free_cancel_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                    // xmin (concurrency token) is a PostgreSQL system column: it exists on every row, so it is not created here.
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bookings", x => x.id);
                    table.CheckConstraint("ck_cancel_reason", "(status = 'Cancelled') = (cancel_reason IS NOT NULL)");
                    table.CheckConstraint("ck_cancel_reason_value", "cancel_reason IN ('CollectionFailed', 'ByCaptain', 'ByOwner', 'ByAdmin')");
                    table.CheckConstraint("ck_commission", "commission_bps BETWEEN 0 AND 10000");
                    table.CheckConstraint("ck_deadline_before_start", "collection_deadline < lower(period)");
                    table.CheckConstraint("ck_kind", "kind IN ('Match', 'OwnerBlock')");
                    table.CheckConstraint("ck_match_fields", "kind <> 'Match' OR num_nonnulls(held_by, hold_expires_at, collection_deadline, free_cancel_until) = 4");
                    table.CheckConstraint("ck_period_shape", "NOT isempty(period) AND lower_inc(period) AND NOT upper_inc(period)");
                    table.CheckConstraint("ck_price", "price_minor >= 0");
                    table.CheckConstraint("ck_status", "status IN ('Held', 'Collecting', 'Confirmed', 'Completed', 'Expired', 'Cancelled')");
                    table.CheckConstraint("ck_version", "version >= 1");
                });

            // Needs btree_gist, installed by the Bootstrap migration in Api.
            migrationBuilder.Sql("""
                ALTER TABLE bookings.bookings
                    ADD CONSTRAINT ex_bookings_no_overlap
                    EXCLUDE USING gist (field_id WITH =, period WITH &&)
                    WHERE (status IN ('Held', 'Collecting', 'Confirmed', 'Completed'));
                """);

            migrationBuilder.CreateTable(
                name: "requests",
                schema: "bookings",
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

            migrationBuilder.CreateIndex(
                name: "ix_bookings_held_by_active",
                schema: "bookings",
                table: "bookings",
                column: "held_by",
                filter: "status IN ('Held', 'Collecting')");

            migrationBuilder.CreateIndex(
                name: "ix_bookings_hold_expiry",
                schema: "bookings",
                table: "bookings",
                column: "hold_expires_at",
                filter: "status = 'Held'");

            migrationBuilder.CreateIndex(
                name: "ux_bookings_one_hold_per_player",
                schema: "bookings",
                table: "bookings",
                column: "held_by",
                unique: true,
                filter: "status = 'Held'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bookings",
                schema: "bookings");

            migrationBuilder.DropTable(
                name: "requests",
                schema: "bookings");
        }
    }
}
