using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Matches.Data.Migrations
{
    /// <inheritdoc />
    public partial class Disputes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "admin_actions",
                schema: "matches",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    admin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    dispute_id = table.Column<Guid>(type: "uuid", nullable: false),
                    match_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision = table.Column<string>(type: "text", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_admin_actions", x => x.id);
                    table.CheckConstraint("ck_action", "action IN ('DisputeAsked', 'DisputeDecided')");
                    table.CheckConstraint("ck_decision", "num_nonnulls(decision, reason) = CASE action WHEN 'DisputeDecided' THEN 2 ELSE 0 END");
                    table.ForeignKey(
                        name: "fk_admin_actions_disputes_dispute_id",
                        column: x => x.dispute_id,
                        principalSchema: "matches",
                        principalTable: "disputes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dispute_answers",
                schema: "matches",
                columns: table => new
                {
                    dispute_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    answer = table.Column<string>(type: "text", nullable: false),
                    answered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dispute_answers", x => new { x.dispute_id, x.player_id });
                    table.CheckConstraint("ck_answer", "answer IN ('ScoreA', 'ScoreB', 'SamePerson', 'OtherPerson', 'DontKnow')");
                    table.ForeignKey(
                        name: "fk_dispute_answers_disputes_dispute_id",
                        column: x => x.dispute_id,
                        principalSchema: "matches",
                        principalTable: "disputes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dispute_files",
                schema: "matches",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dispute_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    storage_key = table.Column<string>(type: "text", nullable: false),
                    content_type = table.Column<string>(type: "text", nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dispute_files", x => x.id);
                    table.CheckConstraint("ck_size", "size_bytes > 0");
                    table.CheckConstraint("ck_type", "content_type IN ('image/jpeg', 'image/png', 'video/mp4', 'video/quicktime')");
                    table.ForeignKey(
                        name: "fk_dispute_files_disputes_dispute_id",
                        column: x => x.dispute_id,
                        principalSchema: "matches",
                        principalTable: "disputes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_dispute_id",
                schema: "matches",
                table: "admin_actions",
                column: "dispute_id");

            migrationBuilder.CreateIndex(
                name: "ix_dispute_files_dispute_id",
                schema: "matches",
                table: "dispute_files",
                column: "dispute_id");

            migrationBuilder.CreateIndex(
                name: "ix_dispute_files_storage_key",
                schema: "matches",
                table: "dispute_files",
                column: "storage_key",
                unique: true);

            migrationBuilder.Sql("""
                CREATE FUNCTION matches.refuse_log_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'matches.admin_actions is append-only' USING ERRCODE = 'restrict_violation';
                END $$;

                CREATE TRIGGER tr_admin_actions_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON matches.admin_actions
                    FOR EACH STATEMENT EXECUTE FUNCTION matches.refuse_log_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "admin_actions",
                schema: "matches");

            migrationBuilder.Sql("DROP FUNCTION matches.refuse_log_change();");

            migrationBuilder.DropTable(
                name: "dispute_answers",
                schema: "matches");

            migrationBuilder.DropTable(
                name: "dispute_files",
                schema: "matches");
        }
    }
}
