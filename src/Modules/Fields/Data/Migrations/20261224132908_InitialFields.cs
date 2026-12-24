using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Fields.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "fields");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "applications",
                schema: "fields",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:IdentitySequenceOptions", "'20001', '1', '', '', 'False', '1'")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    applicant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    form = table.Column<string>(type: "jsonb", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    contract_accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reject_reason = table.Column<string>(type: "text", nullable: true),
                    reject_message = table.Column<string>(type: "text", nullable: true),
                    complex_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_applications", x => x.id);
                    table.CheckConstraint("ck_approved", "(status = 'Approved') = (complex_id IS NOT NULL)");
                    table.CheckConstraint("ck_decided", "status NOT IN ('Approved', 'Rejected') OR (decided_at IS NOT NULL AND decided_by IS NOT NULL)");
                    table.CheckConstraint("ck_rejected", "status <> 'Rejected' OR (reject_reason IS NOT NULL AND reject_message IS NOT NULL)");
                    table.CheckConstraint("ck_status", "status IN ('Draft', 'Submitted', 'Approved', 'Rejected')");
                    table.CheckConstraint("ck_submitted", "status = 'Draft' OR (submitted_at IS NOT NULL AND contract_accepted_at IS NOT NULL)");
                });

            migrationBuilder.CreateTable(
                name: "application_files",
                schema: "fields",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    content_type = table.Column<string>(type: "text", nullable: false),
                    size_bytes = table.Column<int>(type: "integer", nullable: false),
                    storage_key = table.Column<string>(type: "text", nullable: false),
                    uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_application_files", x => x.id);
                    table.CheckConstraint("ck_kind", "kind IN ('Registration', 'DirectorId', 'Lease', 'Photo')");
                    table.CheckConstraint("ck_size", "size_bytes BETWEEN 1 AND 10485760");
                    table.CheckConstraint("ck_type", "content_type IN ('image/jpeg', 'image/png') OR (content_type = 'application/pdf' AND kind <> 'Photo')");
                    table.ForeignKey(
                        name: "fk_application_files_applications_application_id",
                        column: x => x.application_id,
                        principalSchema: "fields",
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "complexes",
                schema: "fields",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: true),
                    company_name = table.Column<string>(type: "text", nullable: false),
                    voen = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    address = table.Column<string>(type: "text", nullable: false),
                    district = table.Column<string>(type: "text", nullable: false),
                    location = table.Column<Point>(type: "geography (point, 4326)", nullable: false),
                    amenities = table.Column<List<string>>(type: "text[]", nullable: false),
                    time_zone = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    hidden_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    hidden_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    hide_reason = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_complexes", x => x.id);
                    table.CheckConstraint("ck_hidden", "(hidden_at IS NULL) = (hide_reason IS NULL)");
                    table.CheckConstraint("ck_hidden_until", "hidden_until IS NULL OR (hidden_at IS NOT NULL AND hidden_until > hidden_at)");
                    table.ForeignKey(
                        name: "fk_complexes_applications_application_id",
                        column: x => x.application_id,
                        principalSchema: "fields",
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "admin_actions",
                schema: "fields",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    admin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: true),
                    complex_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true),
                    hidden_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_admin_actions", x => x.id);
                    table.CheckConstraint("ck_action", "action IN ('ApplicationApproved', 'ApplicationRejected', 'ComplexHidden', 'ComplexShown')");
                    table.CheckConstraint("ck_reason", "action = 'ApplicationApproved' OR reason IS NOT NULL");
                    table.CheckConstraint("ck_target", "(action IN ('ApplicationApproved', 'ApplicationRejected')) = (application_id IS NOT NULL) AND (action <> 'ApplicationRejected') = (complex_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_admin_actions_applications_application_id",
                        column: x => x.application_id,
                        principalSchema: "fields",
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_admin_actions_complexes_complex_id",
                        column: x => x.complex_id,
                        principalSchema: "fields",
                        principalTable: "complexes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "complex_photos",
                schema: "fields",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    complex_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    storage_key = table.Column<string>(type: "text", nullable: false),
                    content_type = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_complex_photos", x => x.id);
                    table.ForeignKey(
                        name: "fk_complex_photos_complexes_complex_id",
                        column: x => x.complex_id,
                        principalSchema: "fields",
                        principalTable: "complexes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "fields",
                schema: "fields",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    complex_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    format = table.Column<string>(type: "text", nullable: false),
                    surface = table.Column<string>(type: "text", nullable: false),
                    indoor = table.Column<bool>(type: "boolean", nullable: false),
                    length_meters = table.Column<int>(type: "integer", nullable: true),
                    width_meters = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fields", x => x.id);
                    table.ForeignKey(
                        name: "fk_fields_complexes_complex_id",
                        column: x => x.complex_id,
                        principalSchema: "fields",
                        principalTable: "complexes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "opening_hours",
                schema: "fields",
                columns: table => new
                {
                    complex_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day = table.Column<string>(type: "text", nullable: false),
                    opens_at = table.Column<int>(type: "integer", nullable: false),
                    closes_at = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_opening_hours", x => new { x.complex_id, x.day });
                    table.CheckConstraint("ck_hours", "opens_at >= 0 AND opens_at < closes_at AND closes_at <= 1800 AND opens_at % 30 = 0 AND closes_at % 30 = 0");
                    table.ForeignKey(
                        name: "fk_opening_hours_complexes_complex_id",
                        column: x => x.complex_id,
                        principalSchema: "fields",
                        principalTable: "complexes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "hour_prices",
                schema: "fields",
                columns: table => new
                {
                    field_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day = table.Column<string>(type: "text", nullable: false),
                    from_minute = table.Column<int>(type: "integer", nullable: false),
                    to_minute = table.Column<int>(type: "integer", nullable: false),
                    price_per_hour_minor = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_hour_prices", x => new { x.field_id, x.day, x.from_minute });
                    table.CheckConstraint("ck_minutes", "from_minute >= 0 AND from_minute < to_minute AND to_minute <= 1800 AND from_minute % 30 = 0 AND to_minute % 30 = 0");
                    table.CheckConstraint("ck_price", "price_per_hour_minor > 0 AND price_per_hour_minor % 100 = 0");
                    table.ForeignKey(
                        name: "fk_hour_prices_fields_field_id",
                        column: x => x.field_id,
                        principalSchema: "fields",
                        principalTable: "fields",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_application_id",
                schema: "fields",
                table: "admin_actions",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_complex_id",
                schema: "fields",
                table: "admin_actions",
                column: "complex_id");

            migrationBuilder.CreateIndex(
                name: "ux_application_files_one_document",
                schema: "fields",
                table: "application_files",
                columns: new[] { "application_id", "kind" },
                unique: true,
                filter: "kind <> 'Photo'");

            migrationBuilder.CreateIndex(
                name: "ix_applications_status_submitted",
                schema: "fields",
                table: "applications",
                columns: new[] { "status", "submitted_at" });

            migrationBuilder.CreateIndex(
                name: "ux_applications_number",
                schema: "fields",
                table: "applications",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_applications_one_open",
                schema: "fields",
                table: "applications",
                column: "applicant_id",
                unique: true,
                filter: "status <> 'Approved'");

            migrationBuilder.CreateIndex(
                name: "ix_complex_photos_complex_id",
                schema: "fields",
                table: "complex_photos",
                column: "complex_id");

            migrationBuilder.CreateIndex(
                name: "ix_complexes_owner",
                schema: "fields",
                table: "complexes",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "ux_complexes_application",
                schema: "fields",
                table: "complexes",
                column: "application_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_fields_complex_id",
                schema: "fields",
                table: "fields",
                column: "complex_id");

            // btree_gist comes from the bootstrap migration in Api.
            migrationBuilder.Sql("""
                ALTER TABLE fields.hour_prices ADD CONSTRAINT ex_hour_prices_no_overlap
                    EXCLUDE USING gist (field_id WITH =, day WITH =, int4range(from_minute, to_minute) WITH &&);

                CREATE FUNCTION fields.refuse_log_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'fields.admin_actions is append-only' USING ERRCODE = 'restrict_violation';
                END $$;

                CREATE TRIGGER tr_admin_actions_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON fields.admin_actions
                    FOR EACH STATEMENT EXECUTE FUNCTION fields.refuse_log_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "admin_actions",
                schema: "fields");

            migrationBuilder.Sql("DROP FUNCTION fields.refuse_log_change();");

            migrationBuilder.DropTable(
                name: "application_files",
                schema: "fields");

            migrationBuilder.DropTable(
                name: "complex_photos",
                schema: "fields");

            migrationBuilder.DropTable(
                name: "hour_prices",
                schema: "fields");

            migrationBuilder.DropTable(
                name: "opening_hours",
                schema: "fields");

            migrationBuilder.DropTable(
                name: "fields",
                schema: "fields");

            migrationBuilder.DropTable(
                name: "complexes",
                schema: "fields");

            migrationBuilder.DropTable(
                name: "applications",
                schema: "fields");
        }
    }
}
