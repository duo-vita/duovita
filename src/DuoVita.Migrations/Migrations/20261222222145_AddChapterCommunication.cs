using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DuoVita.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class AddChapterCommunication : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ContactPreventedAtUtc",
                table: "Worlds",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ChapterMessages",
                columns: table => new
                {
                    MessageId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorldId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Seq = table.Column<long>(type: "bigint", nullable: false),
                    SenderUserName = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SenderParticipantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Body = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChapterMessages", x => x.MessageId);
                    table.ForeignKey(
                        name: "FK_ChapterMessages_Worlds_WorldId",
                        column: x => x.WorldId,
                        principalTable: "Worlds",
                        principalColumn: "WorldId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ChapterReports",
                columns: table => new
                {
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorldId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ReporterUserName = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ReporterParticipantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    MessageIdsJson = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DecisionNote = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResolvedBy = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChapterReports", x => x.ReportId);
                });

            migrationBuilder.CreateTable(
                name: "OperatorAuditEntries",
                columns: table => new
                {
                    AuditEntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorUserName = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SubjectId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OperatorAuditEntries", x => x.AuditEntryId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChapterMessages_CreatedAtUtc",
                table: "ChapterMessages",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ChapterMessages_WorldId_Seq",
                table: "ChapterMessages",
                columns: new[] { "WorldId", "Seq" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChapterReports_ReporterUserName_CreatedAtUtc",
                table: "ChapterReports",
                columns: new[] { "ReporterUserName", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ChapterReports_Status",
                table: "ChapterReports",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_ChapterReports_WorldId_CreatedAtUtc",
                table: "ChapterReports",
                columns: new[] { "WorldId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_OperatorAuditEntries_CreatedAtUtc",
                table: "OperatorAuditEntries",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_OperatorAuditEntries_SubjectId_CreatedAtUtc",
                table: "OperatorAuditEntries",
                columns: new[] { "SubjectId", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChapterMessages");

            migrationBuilder.DropTable(
                name: "ChapterReports");

            migrationBuilder.DropTable(
                name: "OperatorAuditEntries");

            migrationBuilder.DropColumn(
                name: "ContactPreventedAtUtc",
                table: "Worlds");
        }
    }
}
