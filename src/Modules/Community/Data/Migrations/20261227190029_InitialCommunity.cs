using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Community.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCommunity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "community");

            migrationBuilder.CreateTable(
                name: "requests",
                schema: "community",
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
                name: "topics",
                schema: "community",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    section = table.Column<string>(type: "text", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_official = table.Column<bool>(type: "boolean", nullable: false),
                    complex_id = table.Column<Guid>(type: "uuid", nullable: true),
                    complex_name = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    pinned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_topics", x => x.id);
                    table.CheckConstraint("ck_author", "is_official = (author_id IS NULL)");
                    table.CheckConstraint("ck_complex", "(section = 'Reviews' AND NOT is_official) = (complex_id IS NOT NULL) AND (complex_id IS NULL) = (complex_name IS NULL)");
                    table.CheckConstraint("ck_section", "section IN ('Reviews', 'Search', 'Tactics', 'About')");
                    table.CheckConstraint("ck_title", "char_length(title) BETWEEN 5 AND 100");
                });

            migrationBuilder.CreateTable(
                name: "writing_bans",
                schema: "community",
                columns: table => new
                {
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_writing_bans", x => x.player_id);
                });

            migrationBuilder.CreateTable(
                name: "messages",
                schema: "community",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    topic_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: true),
                    text = table.Column<string>(type: "text", nullable: false),
                    quoted_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    hidden_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_messages", x => x.id);
                    table.UniqueConstraint("ak_messages_id_topic_id", x => new { x.id, x.topic_id });
                    table.CheckConstraint("ck_quote", "quoted_id IS NULL OR (id <> topic_id AND quoted_id <> id)");
                    table.CheckConstraint("ck_reply_author", "id = topic_id OR author_id IS NOT NULL");
                    table.CheckConstraint("ck_text", "char_length(text) BETWEEN 1 AND 2000");
                    table.ForeignKey(
                        name: "fk_messages_messages_quoted_id_topic_id",
                        columns: x => new { x.quoted_id, x.topic_id },
                        principalSchema: "community",
                        principalTable: "messages",
                        principalColumns: new[] { "id", "topic_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_messages_topics_topic_id",
                        column: x => x.topic_id,
                        principalSchema: "community",
                        principalTable: "topics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "admin_actions",
                schema: "community",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    admin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    message_id = table.Column<Guid>(type: "uuid", nullable: true),
                    player_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true),
                    details = table.Column<string>(type: "text", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_admin_actions", x => x.id);
                    table.CheckConstraint("ck_action", "action IN ('ComplaintsRejected', 'MessageHidden', 'MessageShown', 'WritingBanned', 'WritingBanLifted', 'TopicPinned', 'TopicUnpinned')");
                    table.CheckConstraint("ck_message", "(action = 'WritingBanLifted') = (message_id IS NULL)");
                    table.CheckConstraint("ck_reason", "(action IN ('MessageShown', 'WritingBanLifted')) = (reason IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_admin_actions_messages_message_id",
                        column: x => x.message_id,
                        principalSchema: "community",
                        principalTable: "messages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "complaints",
                schema: "community",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    comment = table.Column<string>(type: "text", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decision = table.Column<string>(type: "text", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_complaints", x => new { x.message_id, x.player_id });
                    table.CheckConstraint("ck_comment", "reason <> 'Other' OR comment IS NOT NULL");
                    table.CheckConstraint("ck_decided", "(decision IS NULL) = (decided_at IS NULL)");
                    table.CheckConstraint("ck_decision", "decision IN ('Rejected', 'Hidden')");
                    table.CheckConstraint("ck_reason", "reason IN ('Insult', 'Advertising', 'FalseReview', 'Other')");
                    table.ForeignKey(
                        name: "fk_complaints_messages_message_id",
                        column: x => x.message_id,
                        principalSchema: "community",
                        principalTable: "messages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "likes",
                schema: "community",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_likes", x => new { x.message_id, x.player_id });
                    table.ForeignKey(
                        name: "fk_likes_messages_message_id",
                        column: x => x.message_id,
                        principalSchema: "community",
                        principalTable: "messages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_message_id",
                schema: "community",
                table: "admin_actions",
                column: "message_id");

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_player_id_at",
                schema: "community",
                table: "admin_actions",
                columns: new[] { "player_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_complaints_open",
                schema: "community",
                table: "complaints",
                column: "message_id",
                filter: "decision IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_complaints_player_id_at",
                schema: "community",
                table: "complaints",
                columns: new[] { "player_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_messages_author_id_created_at",
                schema: "community",
                table: "messages",
                columns: new[] { "author_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_messages_hidden_at",
                schema: "community",
                table: "messages",
                column: "hidden_at",
                filter: "hidden_at IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_messages_quoted_id_topic_id",
                schema: "community",
                table: "messages",
                columns: new[] { "quoted_id", "topic_id" });

            migrationBuilder.CreateIndex(
                name: "ix_messages_topic_id_created_at",
                schema: "community",
                table: "messages",
                columns: new[] { "topic_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_topics_author_id_created_at",
                schema: "community",
                table: "topics",
                columns: new[] { "author_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_topics_section_created_at",
                schema: "community",
                table: "topics",
                columns: new[] { "section", "created_at" });

            // Append-only: undoing a decision is a new line.
            migrationBuilder.Sql("""
                CREATE FUNCTION community.refuse_log_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'community.admin_actions is append-only' USING ERRCODE = 'restrict_violation';
                END $$;

                CREATE TRIGGER tr_admin_actions_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON community.admin_actions
                    FOR EACH STATEMENT EXECUTE FUNCTION community.refuse_log_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "admin_actions",
                schema: "community");

            migrationBuilder.Sql("DROP FUNCTION community.refuse_log_change();");

            migrationBuilder.DropTable(
                name: "complaints",
                schema: "community");

            migrationBuilder.DropTable(
                name: "likes",
                schema: "community");

            migrationBuilder.DropTable(
                name: "requests",
                schema: "community");

            migrationBuilder.DropTable(
                name: "writing_bans",
                schema: "community");

            migrationBuilder.DropTable(
                name: "messages",
                schema: "community");

            migrationBuilder.DropTable(
                name: "topics",
                schema: "community");
        }
    }
}
