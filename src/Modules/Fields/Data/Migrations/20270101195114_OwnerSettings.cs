using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Fields.Data.Migrations
{
    /// <inheritdoc />
    public partial class OwnerSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_fields_complex_id",
                schema: "fields",
                table: "fields");

            migrationBuilder.DropCheckConstraint(
                name: "ck_action",
                schema: "fields",
                table: "admin_actions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_reason",
                schema: "fields",
                table: "admin_actions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_target",
                schema: "fields",
                table: "admin_actions");

            migrationBuilder.AddColumn<long>(
                name: "number",
                schema: "fields",
                table: "price_changes",
                type: "bigint",
                nullable: false)
                .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "fields",
                table: "fields",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                schema: "fields",
                table: "fields",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "request_hash",
                schema: "fields",
                table: "fields",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "request_id",
                schema: "fields",
                table: "fields",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "fields",
                table: "fields",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "history_from",
                schema: "fields",
                table: "complexes",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<int>(
                name: "settings_version",
                schema: "fields",
                table: "complexes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "change_id",
                schema: "fields",
                table: "admin_actions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "complex_changes",
                schema: "fields",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    complex_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    old = table.Column<string>(type: "jsonb", nullable: false),
                    @new = table.Column<string>(name: "new", type: "jsonb", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_complex_changes", x => x.id);
                    table.CheckConstraint("ck_closed", "(status = 'Waiting') = (closed_at IS NULL)");
                    table.CheckConstraint("ck_decided", "(status IN ('Approved', 'Rejected')) = (decided_by IS NOT NULL)");
                    table.CheckConstraint("ck_reason", "(status = 'Rejected') = (reason IS NOT NULL)");
                    table.CheckConstraint("ck_status", "status IN ('Waiting', 'Approved', 'Rejected', 'Replaced', 'Withdrawn')");
                    table.ForeignKey(
                        name: "fk_complex_changes_complexes_complex_id",
                        column: x => x.complex_id,
                        principalSchema: "fields",
                        principalTable: "complexes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "photo_uploads",
                schema: "fields",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    complex_id = table.Column<Guid>(type: "uuid", nullable: false),
                    storage_key = table.Column<string>(type: "text", nullable: false),
                    content_type = table.Column<string>(type: "text", nullable: false),
                    uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_photo_uploads", x => x.id);
                    table.CheckConstraint("ck_type", "content_type IN ('image/jpeg', 'image/png')");
                    table.ForeignKey(
                        name: "fk_photo_uploads_complexes_complex_id",
                        column: x => x.complex_id,
                        principalSchema: "fields",
                        principalTable: "complexes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "owner_actions",
                schema: "fields",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    complex_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<Guid>(type: "uuid", nullable: true),
                    change_id = table.Column<Guid>(type: "uuid", nullable: true),
                    before = table.Column<string>(type: "jsonb", nullable: true),
                    after = table.Column<string>(type: "jsonb", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_owner_actions", x => x.id);
                    table.CheckConstraint("ck_action", "action IN ('HoursChanged', 'AmenitiesChanged', 'ChangeSent', 'ChangeWithdrawn', 'FieldAdded', 'FieldChanged', 'FieldSwitchedOff', 'FieldSwitchedOn')");
                    table.CheckConstraint("ck_target", "(action LIKE 'Field%') = (field_id IS NOT NULL) AND (action LIKE 'Change%') = (change_id IS NOT NULL)");
                    table.CheckConstraint("ck_values", "action NOT IN ('HoursChanged', 'AmenitiesChanged', 'FieldChanged') OR num_nulls(before, after) = 0");
                    table.ForeignKey(
                        name: "fk_owner_actions_complex_changes_change_id",
                        column: x => x.change_id,
                        principalSchema: "fields",
                        principalTable: "complex_changes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_owner_actions_complexes_complex_id",
                        column: x => x.complex_id,
                        principalSchema: "fields",
                        principalTable: "complexes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_owner_actions_fields_field_id",
                        column: x => x.field_id,
                        principalSchema: "fields",
                        principalTable: "fields",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_fields_request",
                schema: "fields",
                table: "fields",
                columns: new[] { "complex_id", "request_id" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_request",
                schema: "fields",
                table: "fields",
                sql: "(request_id IS NULL) = (request_hash IS NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_change_id",
                schema: "fields",
                table: "admin_actions",
                column: "change_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_action",
                schema: "fields",
                table: "admin_actions",
                sql: "action IN ('ApplicationApproved', 'ApplicationRejected', 'ComplexHidden', 'ComplexShown', 'ChangeApproved', 'ChangeRejected')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_reason",
                schema: "fields",
                table: "admin_actions",
                sql: "action IN ('ApplicationApproved', 'ChangeApproved') OR reason IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_target",
                schema: "fields",
                table: "admin_actions",
                sql: "(action IN ('ApplicationApproved', 'ApplicationRejected')) = (application_id IS NOT NULL) AND (action <> 'ApplicationRejected') = (complex_id IS NOT NULL) AND (action IN ('ChangeApproved', 'ChangeRejected')) = (change_id IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_complex_changes_complex",
                schema: "fields",
                table: "complex_changes",
                columns: new[] { "complex_id", "number" });

            migrationBuilder.CreateIndex(
                name: "ix_complex_changes_status",
                schema: "fields",
                table: "complex_changes",
                columns: new[] { "status", "sent_at" });

            migrationBuilder.CreateIndex(
                name: "ux_complex_changes_one_waiting",
                schema: "fields",
                table: "complex_changes",
                column: "complex_id",
                unique: true,
                filter: "status = 'Waiting'");

            migrationBuilder.CreateIndex(
                name: "ix_owner_actions_change_id",
                schema: "fields",
                table: "owner_actions",
                column: "change_id");

            migrationBuilder.CreateIndex(
                name: "ix_owner_actions_complex",
                schema: "fields",
                table: "owner_actions",
                columns: new[] { "complex_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_owner_actions_field_id",
                schema: "fields",
                table: "owner_actions",
                column: "field_id");

            migrationBuilder.CreateIndex(
                name: "ix_photo_uploads_complex_id",
                schema: "fields",
                table: "photo_uploads",
                column: "complex_id");

            migrationBuilder.AddForeignKey(
                name: "fk_admin_actions_complex_changes_change_id",
                schema: "fields",
                table: "admin_actions",
                column: "change_id",
                principalSchema: "fields",
                principalTable: "complex_changes",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // A complex came with all its fields. Its logs are complete only from now on.
            migrationBuilder.Sql("""
                UPDATE fields.fields f SET created_at = c.created_at FROM fields.complexes c WHERE c.id = f.complex_id;

                ALTER TABLE fields.fields ALTER COLUMN created_at DROP DEFAULT, ALTER COLUMN is_active DROP DEFAULT;
                ALTER TABLE fields.complexes ALTER COLUMN history_from DROP DEFAULT;

                CREATE FUNCTION fields.refuse_owner_log_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'fields.owner_actions is append-only' USING ERRCODE = 'restrict_violation';
                END $$;

                CREATE TRIGGER tr_owner_actions_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON fields.owner_actions
                    FOR EACH STATEMENT EXECUTE FUNCTION fields.refuse_owner_log_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_admin_actions_complex_changes_change_id",
                schema: "fields",
                table: "admin_actions");

            migrationBuilder.DropTable(
                name: "owner_actions",
                schema: "fields");

            migrationBuilder.Sql("DROP FUNCTION fields.refuse_owner_log_change();");

            migrationBuilder.DropTable(
                name: "photo_uploads",
                schema: "fields");

            migrationBuilder.DropTable(
                name: "complex_changes",
                schema: "fields");

            migrationBuilder.DropIndex(
                name: "ux_fields_request",
                schema: "fields",
                table: "fields");

            migrationBuilder.DropCheckConstraint(
                name: "ck_request",
                schema: "fields",
                table: "fields");

            migrationBuilder.DropIndex(
                name: "ix_admin_actions_change_id",
                schema: "fields",
                table: "admin_actions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_action",
                schema: "fields",
                table: "admin_actions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_reason",
                schema: "fields",
                table: "admin_actions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_target",
                schema: "fields",
                table: "admin_actions");

            migrationBuilder.DropColumn(
                name: "number",
                schema: "fields",
                table: "price_changes");

            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "fields",
                table: "fields");

            migrationBuilder.DropColumn(
                name: "is_active",
                schema: "fields",
                table: "fields");

            migrationBuilder.DropColumn(
                name: "request_hash",
                schema: "fields",
                table: "fields");

            migrationBuilder.DropColumn(
                name: "request_id",
                schema: "fields",
                table: "fields");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "fields",
                table: "fields");

            migrationBuilder.DropColumn(
                name: "history_from",
                schema: "fields",
                table: "complexes");

            migrationBuilder.DropColumn(
                name: "settings_version",
                schema: "fields",
                table: "complexes");

            migrationBuilder.DropColumn(
                name: "change_id",
                schema: "fields",
                table: "admin_actions");

            migrationBuilder.CreateIndex(
                name: "ix_fields_complex_id",
                schema: "fields",
                table: "fields",
                column: "complex_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_action",
                schema: "fields",
                table: "admin_actions",
                sql: "action IN ('ApplicationApproved', 'ApplicationRejected', 'ComplexHidden', 'ComplexShown')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_reason",
                schema: "fields",
                table: "admin_actions",
                sql: "action = 'ApplicationApproved' OR reason IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_target",
                schema: "fields",
                table: "admin_actions",
                sql: "(action IN ('ApplicationApproved', 'ApplicationRejected')) = (application_id IS NOT NULL) AND (action <> 'ApplicationRejected') = (complex_id IS NOT NULL)");
        }
    }
}
