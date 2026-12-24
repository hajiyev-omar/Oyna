using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Identity.Data.Migrations
{
    /// <inheritdoc />
    public partial class AdminUsers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "block_reason",
                schema: "identity",
                table: "users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "blocked_at",
                schema: "identity",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "blocked_until",
                schema: "identity",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "login_unlocked_at",
                schema: "identity",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "number",
                schema: "identity",
                table: "users",
                type: "bigint",
                nullable: false,
                defaultValue: 0L)
                .Annotation("Npgsql:IdentitySequenceOptions", "'100001', '1', '', '', 'False', '1'")
                .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn);

            migrationBuilder.AddColumn<int>(
                name: "session_version",
                schema: "identity",
                table: "users",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "warned_at",
                schema: "identity",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "warning_reason",
                schema: "identity",
                table: "users",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "admin_actions",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    admin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    role = table.Column<string>(type: "text", nullable: true),
                    blocked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_admin_actions", x => x.id);
                    table.CheckConstraint("ck_action", "action IN ('Blocked', 'Unblocked', 'Warned', 'WarningCleared', 'PhoneChanged', 'LoginLockCleared', 'RoleGranted', 'RoleRevoked')");
                    table.CheckConstraint("ck_role", "(action IN ('RoleGranted', 'RoleRevoked')) = (role IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_admin_actions_users_admin_id",
                        column: x => x.admin_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_admin_actions_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "phone_changes",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    old_phone = table.Column<string>(type: "text", nullable: false),
                    new_phone = table.Column<string>(type: "text", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_phone_changes", x => x.id);
                    table.ForeignKey(
                        name: "fk_phone_changes_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_users_number",
                schema: "identity",
                table: "users",
                column: "number",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_block_date",
                schema: "identity",
                table: "users",
                sql: "blocked_until IS NULL OR (blocked_at IS NOT NULL AND blocked_until > blocked_at)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_warning",
                schema: "identity",
                table: "users",
                sql: "(warned_at IS NULL) = (warning_reason IS NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_admin_id",
                schema: "identity",
                table: "admin_actions",
                column: "admin_id");

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_user_at",
                schema: "identity",
                table: "admin_actions",
                columns: new[] { "user_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_phone_changes_user_at",
                schema: "identity",
                table: "phone_changes",
                columns: new[] { "user_id", "changed_at" });

            // Append-only: the log of admin actions can only grow.
            migrationBuilder.Sql("""
                CREATE FUNCTION identity.refuse_log_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'identity.admin_actions is append-only' USING ERRCODE = 'restrict_violation';
                END $$;

                CREATE TRIGGER tr_admin_actions_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON identity.admin_actions
                    FOR EACH STATEMENT EXECUTE FUNCTION identity.refuse_log_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "admin_actions",
                schema: "identity");

            migrationBuilder.Sql("DROP FUNCTION identity.refuse_log_change();");

            migrationBuilder.DropTable(
                name: "phone_changes",
                schema: "identity");

            migrationBuilder.DropIndex(
                name: "ux_users_number",
                schema: "identity",
                table: "users");

            migrationBuilder.DropCheckConstraint(
                name: "ck_block_date",
                schema: "identity",
                table: "users");

            migrationBuilder.DropCheckConstraint(
                name: "ck_warning",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "block_reason",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "blocked_at",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "blocked_until",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "login_unlocked_at",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "number",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "session_version",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "warned_at",
                schema: "identity",
                table: "users");

            migrationBuilder.DropColumn(
                name: "warning_reason",
                schema: "identity",
                table: "users");
        }
    }
}
