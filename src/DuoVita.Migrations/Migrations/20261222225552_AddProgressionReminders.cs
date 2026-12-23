using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DuoVita.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class AddProgressionReminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PairProgress",
                columns: table => new
                {
                    PairKey = table.Column<string>(type: "character varying(65)", maxLength: 65, nullable: false),
                    SequenceId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SequenceVersion = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CurrentChapterId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PairProgress", x => x.PairKey);
                });

            migrationBuilder.CreateTable(
                name: "PairTransitions",
                columns: table => new
                {
                    TransitionKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    PairKey = table.Column<string>(type: "character varying(65)", maxLength: 65, nullable: false),
                    SequenceId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SequenceVersion = table.Column<int>(type: "integer", nullable: false),
                    FromChapterId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    FromScenarioDefinitionId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    NextPosition = table.Column<int>(type: "integer", nullable: false),
                    NextScenarioDefinitionId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ResultState = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PairTransitions", x => x.TransitionKey);
                });

            migrationBuilder.CreateTable(
                name: "ReminderDeliveries",
                columns: table => new
                {
                    DeliveryId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParticipantUserName = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PairKey = table.Column<string>(type: "character varying(65)", maxLength: 65, nullable: false),
                    ChapterId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PendingItemId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    MessageKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReminderDeliveries", x => x.DeliveryId);
                });

            migrationBuilder.CreateTable(
                name: "ReminderSchedules",
                columns: table => new
                {
                    ScheduleId = table.Column<Guid>(type: "uuid", nullable: false),
                    PairKey = table.Column<string>(type: "character varying(65)", maxLength: 65, nullable: false),
                    ChapterId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PendingItemId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ParticipantUserName = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DueUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    NextDueUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SuppressionReason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    DeliveryAttempts = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DeliveredAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReminderSchedules", x => x.ScheduleId);
                });

            migrationBuilder.CreateTable(
                name: "ReminderSettings",
                columns: table => new
                {
                    UserName = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    OptIn = table.Column<bool>(type: "boolean", nullable: false),
                    IanaTimeZone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    QuietStartMinutes = table.Column<int>(type: "integer", nullable: true),
                    QuietEndMinutes = table.Column<int>(type: "integer", nullable: true),
                    CapPerPendingItem = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReminderSettings", x => x.UserName);
                });

            migrationBuilder.CreateTable(
                name: "ScenarioSequences",
                columns: table => new
                {
                    SequenceId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScenarioSequences", x => new { x.SequenceId, x.Version });
                });

            migrationBuilder.CreateTable(
                name: "ScenarioSequenceEntries",
                columns: table => new
                {
                    SequenceId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SequenceVersion = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    ScenarioDefinitionId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ScenarioDefinitionVersion = table.Column<int>(type: "integer", nullable: false),
                    SnapshotHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScenarioSequenceEntries", x => new { x.SequenceId, x.SequenceVersion, x.Position });
                    table.ForeignKey(
                        name: "FK_ScenarioSequenceEntries_ScenarioSequences_SequenceId_Sequen~",
                        columns: x => new { x.SequenceId, x.SequenceVersion },
                        principalTable: "ScenarioSequences",
                        principalColumns: new[] { "SequenceId", "Version" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PairTransitions_PairKey_CreatedAtUtc",
                table: "PairTransitions",
                columns: new[] { "PairKey", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ReminderDeliveries_ParticipantUserName_CreatedAtUtc",
                table: "ReminderDeliveries",
                columns: new[] { "ParticipantUserName", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ReminderDeliveries_ParticipantUserName_PendingItemId_Kind",
                table: "ReminderDeliveries",
                columns: new[] { "ParticipantUserName", "PendingItemId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReminderSchedules_NextDueUtc_State",
                table: "ReminderSchedules",
                columns: new[] { "NextDueUtc", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_ReminderSchedules_PairKey",
                table: "ReminderSchedules",
                column: "PairKey");

            migrationBuilder.CreateIndex(
                name: "IX_ReminderSchedules_ParticipantUserName_PendingItemId_Kind",
                table: "ReminderSchedules",
                columns: new[] { "ParticipantUserName", "PendingItemId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ScenarioSequenceEntries_SequenceId_SequenceVersion_Scenario~",
                table: "ScenarioSequenceEntries",
                columns: new[] { "SequenceId", "SequenceVersion", "ScenarioDefinitionId" },
                unique: true);

            // Approved sequence data (FR-202/FR-209): version 1 of the core sequence starts with
            // the approved Feature 002 first-home scenario definition. Its snapshot hash is the
            // canonical SHA-256 verified against content/scenarios/first-home/v1 by tests. No
            // successors are approved yet, so the sequence is exhausted after the first entry and
            // pairs render the neutral sequence-complete state — nothing is ever invented.
            migrationBuilder.InsertData(
                table: "ScenarioSequences",
                columns: new[] { "SequenceId", "Version", "Status", "CreatedAtUtc" },
                values: new object[] { "core-v1", 1, "approved", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero) });

            migrationBuilder.InsertData(
                table: "ScenarioSequenceEntries",
                columns: new[] { "SequenceId", "SequenceVersion", "Position", "ScenarioDefinitionId", "ScenarioDefinitionVersion", "SnapshotHash" },
                values: new object[] { "core-v1", 1, 1, "first-home", 1, "3b899b16c9a5c9c97a85ab8d585c836a66b5fdd0b3308ab681f24c20fa4e82c7" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PairProgress");

            migrationBuilder.DropTable(
                name: "PairTransitions");

            migrationBuilder.DropTable(
                name: "ReminderDeliveries");

            migrationBuilder.DropTable(
                name: "ReminderSchedules");

            migrationBuilder.DropTable(
                name: "ReminderSettings");

            migrationBuilder.DropTable(
                name: "ScenarioSequenceEntries");

            migrationBuilder.DropTable(
                name: "ScenarioSequences");
        }
    }
}
