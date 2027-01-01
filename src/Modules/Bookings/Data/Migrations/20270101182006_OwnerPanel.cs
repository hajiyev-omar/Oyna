using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using NpgsqlTypes;

#nullable disable

namespace Bookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class OwnerPanel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_kind",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.AddColumn<long>(
                name: "number",
                schema: "bookings",
                table: "bookings",
                type: "bigint",
                nullable: false,
                defaultValue: 0L)
                .Annotation("Npgsql:IdentitySequenceOptions", "'80001', '1', '', '', 'False', '1'")
                .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn);

            migrationBuilder.CreateTable(
                name: "closings",
                schema: "bookings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<NpgsqlRange<DateTime>>(type: "tstzrange", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    comment = table.Column<string>(type: "text", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    undone_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_closings", x => x.id);
                    table.CheckConstraint("ck_period_shape", "NOT isempty(period) AND lower_inc(period) AND NOT upper_inc(period)");
                    table.CheckConstraint("ck_reason", "reason IN ('Repair', 'OwnUse', 'Other')");
                });

            migrationBuilder.CreateTable(
                name: "own_bookings",
                schema: "bookings",
                columns: table => new
                {
                    booking_id = table.Column<Guid>(type: "uuid", nullable: false),
                    series_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_name = table.Column<string>(type: "text", nullable: false),
                    customer_phone = table.Column<string>(type: "text", nullable: true),
                    note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_own_bookings", x => x.booking_id);
                    table.ForeignKey(
                        name: "fk_own_bookings_bookings_booking_id",
                        column: x => x.booking_id,
                        principalSchema: "bookings",
                        principalTable: "bookings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "actions",
                schema: "bookings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "text", nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target = table.Column<string>(type: "text", nullable: true),
                    closing_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_actions", x => x.id);
                    table.CheckConstraint("ck_action", "action IN ('OwnBookingCreated', 'BookingCancelled', 'TimeClosed', 'ClosingUndone')");
                    table.CheckConstraint("ck_booking", "(action IN ('OwnBookingCreated', 'BookingCancelled')) = (booking_id IS NOT NULL)");
                    table.CheckConstraint("ck_closing", "action NOT IN ('TimeClosed', 'ClosingUndone') OR closing_id IS NOT NULL");
                    table.CheckConstraint("ck_role", "role IN ('Owner', 'Manager', 'Admin')");
                    table.CheckConstraint("ck_target", "(action = 'BookingCancelled') = (target IS NOT NULL)");
                    table.CheckConstraint("ck_target_value", "target IN ('Match', 'Hold', 'Own')");
                    table.ForeignKey(
                        name: "fk_actions_bookings_booking_id",
                        column: x => x.booking_id,
                        principalSchema: "bookings",
                        principalTable: "bookings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_actions_closings_closing_id",
                        column: x => x.closing_id,
                        principalSchema: "bookings",
                        principalTable: "closings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_kind",
                schema: "bookings",
                table: "bookings",
                sql: "kind IN ('Match', 'Own', 'Championship')");

            migrationBuilder.CreateIndex(
                name: "ix_actions_booking_id",
                schema: "bookings",
                table: "actions",
                column: "booking_id");

            migrationBuilder.CreateIndex(
                name: "ix_actions_closing_id",
                schema: "bookings",
                table: "actions",
                column: "closing_id");

            migrationBuilder.CreateIndex(
                name: "ix_own_bookings_series_id",
                schema: "bookings",
                table: "own_bookings",
                column: "series_id");

            // The closings: one at a time for every hour, and no new booking inside. Bookings that were there before stay, so the trigger
            // looks only at new ones. The code asks first, under the lock of the field; this is the guarantee.
            migrationBuilder.Sql("""
                ALTER TABLE bookings.closings ADD CONSTRAINT ex_closings_no_overlap
                    EXCLUDE USING gist (field_id WITH =, period WITH &&) WHERE (undone_at IS NULL);

                CREATE FUNCTION bookings.refuse_closed_time() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW.status IN ('Held', 'Confirmed') AND EXISTS (
                        SELECT 1 FROM bookings.closings c
                        WHERE c.field_id = NEW.field_id AND c.undone_at IS NULL AND c.period && NEW.period) THEN
                        RAISE EXCEPTION 'the owner has closed this time'
                            USING ERRCODE = 'exclusion_violation', CONSTRAINT = 'tr_bookings_not_closed';
                    END IF;
                    RETURN NEW;
                END $$;

                CREATE TRIGGER tr_bookings_not_closed
                    BEFORE INSERT ON bookings.bookings
                    FOR EACH ROW EXECUTE FUNCTION bookings.refuse_closed_time();

                CREATE FUNCTION bookings.refuse_log_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'bookings.actions is append-only' USING ERRCODE = 'restrict_violation';
                END $$;

                CREATE TRIGGER tr_actions_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON bookings.actions
                    FOR EACH STATEMENT EXECUTE FUNCTION bookings.refuse_log_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER tr_bookings_not_closed ON bookings.bookings;
                DROP FUNCTION bookings.refuse_closed_time();
                """);

            migrationBuilder.DropTable(
                name: "actions",
                schema: "bookings");

            migrationBuilder.Sql("DROP FUNCTION bookings.refuse_log_change();");

            migrationBuilder.DropTable(
                name: "own_bookings",
                schema: "bookings");

            migrationBuilder.DropTable(
                name: "closings",
                schema: "bookings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_kind",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "number",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.AddCheckConstraint(
                name: "ck_kind",
                schema: "bookings",
                table: "bookings",
                sql: "kind IN ('Match', 'OwnerBlock', 'Championship')");
        }
    }
}
