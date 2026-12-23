using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DuoVita.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class AddFeedbackMeasurement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ChapterFeedbackAnswers",
                columns: table => new
                {
                    AnswerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChapterId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ParticipantRef = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Choice = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RetentionClosesAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SupersededAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SupersededPrevious = table.Column<bool>(type: "boolean", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChapterFeedbackAnswers", x => x.AnswerId);
                });

            migrationBuilder.CreateTable(
                name: "ProductEvents",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ChapterId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    EventName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ParticipantRef = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    OccurredDayUtc = table.Column<DateOnly>(type: "date", nullable: false),
                    PayloadJson = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductEvents", x => x.EventId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChapterFeedbackAnswers_ChapterId_ParticipantRef",
                table: "ChapterFeedbackAnswers",
                columns: new[] { "ChapterId", "ParticipantRef" },
                unique: true,
                filter: "\"SupersededAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ChapterFeedbackAnswers_ChapterId_ParticipantRef_Idempotency~",
                table: "ChapterFeedbackAnswers",
                columns: new[] { "ChapterId", "ParticipantRef", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChapterFeedbackAnswers_ChapterId_SubmittedAtUtc",
                table: "ChapterFeedbackAnswers",
                columns: new[] { "ChapterId", "SubmittedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductEvents_ChapterId",
                table: "ProductEvents",
                column: "ChapterId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductEvents_EventName_OccurredDayUtc",
                table: "ProductEvents",
                columns: new[] { "EventName", "OccurredDayUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductEvents_IdempotencyKey",
                table: "ProductEvents",
                column: "IdempotencyKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChapterFeedbackAnswers");

            migrationBuilder.DropTable(
                name: "ProductEvents");
        }
    }
}
