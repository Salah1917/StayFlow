using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StayFlow.Modules.Messaging.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialMessaging : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "messaging");

            migrationBuilder.CreateTable(
                name: "conversations",
                schema: "messaging",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    listing_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    guest_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    host_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    last_message_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    last_message_preview = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    first_guest_message_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    first_host_reply_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    response_time_minutes = table.Column<double>(type: "float", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_conversations", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "messages",
                schema: "messaging",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    conversation_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    sender_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    client_message_id = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    body = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    was_masked = table.Column<bool>(type: "bit", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_messages", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_conversations_host_id",
                schema: "messaging",
                table: "conversations",
                column: "host_id");

            migrationBuilder.CreateIndex(
                name: "ux_conversations_guest_host_listing",
                schema: "messaging",
                table: "conversations",
                columns: new[] { "guest_id", "host_id", "listing_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_messages_conversation_created_id",
                schema: "messaging",
                table: "messages",
                columns: new[] { "conversation_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_messages_conversation_client_msg",
                schema: "messaging",
                table: "messages",
                columns: new[] { "conversation_id", "client_message_id" },
                unique: true,
                filter: "[client_message_id] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "conversations",
                schema: "messaging");

            migrationBuilder.DropTable(
                name: "messages",
                schema: "messaging");
        }
    }
}
