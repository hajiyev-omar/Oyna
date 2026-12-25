using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveCollection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_bookings_held_by_active",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cancel_reason_value",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_commission",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_deadline_before_start",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_match_fields",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_status",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "collection_deadline",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "commission_bps",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "free_cancel_until",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.CreateIndex(
                name: "ix_bookings_held_by_active",
                schema: "bookings",
                table: "bookings",
                column: "held_by",
                filter: "status IN ('Held', 'Confirmed')");

            // The constraint names the statuses that take a slot; its filter cannot be changed in place.
            migrationBuilder.Sql("""
                ALTER TABLE bookings.bookings DROP CONSTRAINT ex_bookings_no_overlap;
                ALTER TABLE bookings.bookings
                    ADD CONSTRAINT ex_bookings_no_overlap
                    EXCLUDE USING gist (field_id WITH =, period WITH &&)
                    WHERE (status IN ('Held', 'Confirmed', 'Completed'));
                """);

            migrationBuilder.AddCheckConstraint(
                name: "ck_cancel_reason_value",
                schema: "bookings",
                table: "bookings",
                sql: "cancel_reason IN ('ByCaptain', 'NotGathered', 'ByOwner', 'ByAdmin')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_match_fields",
                schema: "bookings",
                table: "bookings",
                sql: "kind <> 'Match' OR num_nonnulls(held_by, hold_expires_at) = 2");

            migrationBuilder.AddCheckConstraint(
                name: "ck_status",
                schema: "bookings",
                table: "bookings",
                sql: "status IN ('Held', 'Confirmed', 'Completed', 'Expired', 'Cancelled')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_bookings_held_by_active",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cancel_reason_value",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_match_fields",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_status",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "collection_deadline",
                schema: "bookings",
                table: "bookings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "commission_bps",
                schema: "bookings",
                table: "bookings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "free_cancel_until",
                schema: "bookings",
                table: "bookings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_bookings_held_by_active",
                schema: "bookings",
                table: "bookings",
                column: "held_by",
                filter: "status IN ('Held', 'Collecting', 'Confirmed')");

            // The constraint names the statuses that take a slot; its filter cannot be changed in place.
            migrationBuilder.Sql("""
                ALTER TABLE bookings.bookings DROP CONSTRAINT ex_bookings_no_overlap;
                ALTER TABLE bookings.bookings
                    ADD CONSTRAINT ex_bookings_no_overlap
                    EXCLUDE USING gist (field_id WITH =, period WITH &&)
                    WHERE (status IN ('Held', 'Collecting', 'Confirmed', 'Completed'));
                """);

            migrationBuilder.AddCheckConstraint(
                name: "ck_cancel_reason_value",
                schema: "bookings",
                table: "bookings",
                sql: "cancel_reason IN ('CollectionFailed', 'ByCaptain', 'ByOwner', 'ByAdmin')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_commission",
                schema: "bookings",
                table: "bookings",
                sql: "commission_bps BETWEEN 0 AND 10000");

            migrationBuilder.AddCheckConstraint(
                name: "ck_deadline_before_start",
                schema: "bookings",
                table: "bookings",
                sql: "collection_deadline < lower(period)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_match_fields",
                schema: "bookings",
                table: "bookings",
                sql: "kind <> 'Match' OR num_nonnulls(held_by, hold_expires_at, collection_deadline, free_cancel_until) = 4");

            migrationBuilder.AddCheckConstraint(
                name: "ck_status",
                schema: "bookings",
                table: "bookings",
                sql: "status IN ('Held', 'Collecting', 'Confirmed', 'Completed', 'Expired', 'Cancelled')");
        }
    }
}
