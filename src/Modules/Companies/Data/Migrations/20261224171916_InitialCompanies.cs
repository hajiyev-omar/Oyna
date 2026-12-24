using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Companies.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCompanies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "companies");

            migrationBuilder.CreateTable(
                name: "applications",
                schema: "companies",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:IdentitySequenceOptions", "'30001', '1', '', '', 'False', '1'")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    applicant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    form = table.Column<string>(type: "jsonb", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reject_reason = table.Column<string>(type: "text", nullable: true),
                    reject_message = table.Column<string>(type: "text", nullable: true),
                    company_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_applications", x => x.id);
                    table.CheckConstraint("ck_approved", "(status = 'Approved') = (company_id IS NOT NULL)");
                    table.CheckConstraint("ck_decided", "status NOT IN ('Approved', 'Rejected') OR (decided_at IS NOT NULL AND decided_by IS NOT NULL)");
                    table.CheckConstraint("ck_rejected", "status <> 'Rejected' OR (reject_reason IS NOT NULL AND reject_message IS NOT NULL)");
                    table.CheckConstraint("ck_status", "status IN ('Draft', 'Submitted', 'Approved', 'Rejected')");
                    table.CheckConstraint("ck_submitted", "status = 'Draft' OR submitted_at IS NOT NULL");
                });

            migrationBuilder.CreateTable(
                name: "application_files",
                schema: "companies",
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
                    table.CheckConstraint("ck_kind", "kind = 'Registration'");
                    table.CheckConstraint("ck_size", "size_bytes BETWEEN 1 AND 10485760");
                    table.CheckConstraint("ck_type", "content_type = 'application/pdf'");
                    table.ForeignKey(
                        name: "fk_application_files_applications_application_id",
                        column: x => x.application_id,
                        principalSchema: "companies",
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "companies",
                schema: "companies",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    voen = table.Column<string>(type: "text", nullable: false),
                    email_domain = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_companies", x => x.id);
                    table.CheckConstraint("ck_email_domain", "email_domain = lower(email_domain)");
                    table.CheckConstraint("ck_voen", "voen ~ '^[0-9]{10}$'");
                    table.ForeignKey(
                        name: "fk_companies_applications_application_id",
                        column: x => x.application_id,
                        principalSchema: "companies",
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "admin_actions",
                schema: "companies",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    admin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_admin_actions", x => x.id);
                    table.CheckConstraint("ck_action", "action IN ('ApplicationApproved', 'ApplicationRejected')");
                    table.CheckConstraint("ck_company", "(action = 'ApplicationApproved') = (company_id IS NOT NULL)");
                    table.CheckConstraint("ck_reason", "(action = 'ApplicationRejected') = (reason IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_admin_actions_applications_application_id",
                        column: x => x.application_id,
                        principalSchema: "companies",
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_admin_actions_companies_company_id",
                        column: x => x.company_id,
                        principalSchema: "companies",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_hr",
                schema: "companies",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company_hr", x => x.user_id);
                    table.ForeignKey(
                        name: "fk_company_hr_companies_company_id",
                        column: x => x.company_id,
                        principalSchema: "companies",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_application_id",
                schema: "companies",
                table: "admin_actions",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_company_id",
                schema: "companies",
                table: "admin_actions",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ux_application_files_one_document",
                schema: "companies",
                table: "application_files",
                columns: new[] { "application_id", "kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_applications_status_submitted",
                schema: "companies",
                table: "applications",
                columns: new[] { "status", "submitted_at" });

            migrationBuilder.CreateIndex(
                name: "ux_applications_applicant",
                schema: "companies",
                table: "applications",
                column: "applicant_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_applications_number",
                schema: "companies",
                table: "applications",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_companies_application_id",
                schema: "companies",
                table: "companies",
                column: "application_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_companies_email_domain",
                schema: "companies",
                table: "companies",
                column: "email_domain",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_companies_voen",
                schema: "companies",
                table: "companies",
                column: "voen",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_company_hr_company_id",
                schema: "companies",
                table: "company_hr",
                column: "company_id");

            migrationBuilder.Sql("""
                CREATE FUNCTION companies.refuse_log_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'companies.admin_actions is append-only' USING ERRCODE = 'restrict_violation';
                END $$;

                CREATE TRIGGER tr_admin_actions_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON companies.admin_actions
                    FOR EACH STATEMENT EXECUTE FUNCTION companies.refuse_log_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "admin_actions",
                schema: "companies");

            migrationBuilder.Sql("DROP FUNCTION companies.refuse_log_change();");

            migrationBuilder.DropTable(
                name: "application_files",
                schema: "companies");

            migrationBuilder.DropTable(
                name: "company_hr",
                schema: "companies");

            migrationBuilder.DropTable(
                name: "companies",
                schema: "companies");

            migrationBuilder.DropTable(
                name: "applications",
                schema: "companies");
        }
    }
}
