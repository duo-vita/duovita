using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DuoVita.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class FirstPlayableChapterPersistence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CompletedAtUtc",
                table: "Worlds",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EndedAtUtc",
                table: "Worlds",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EndedByParticipantId",
                table: "Worlds",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Lifecycle",
                table: "Worlds",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScenarioDefinitionId",
                table: "Worlds",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ScenarioDefinitionVersion",
                table: "Worlds",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScenarioSnapshotHash",
                table: "Worlds",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScenarioSnapshotJson",
                table: "Worlds",
                type: "text",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "DisplayNameRu",
                table: "WorldParticipants",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "DisplayNameEn",
                table: "WorldParticipants",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AddColumn<string>(
                name: "ActiveConsentVersion",
                table: "WorldParticipants",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AdultConfirmed",
                table: "WorldParticipants",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ExitedAtUtc",
                table: "WorldParticipants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "JoinedAtUtc",
                table: "WorldParticipants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Locale",
                table: "WorldParticipants",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MembershipStatus",
                table: "WorldParticipants",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ParticipantId",
                table: "WorldParticipants",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PrivacyAcknowledged",
                table: "WorldParticipants",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PrivacyVersion",
                table: "WorldParticipants",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ExpectedWorldVersion",
                table: "Purchases",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Resolution",
                table: "Purchases",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ResolvedAtUtc",
                table: "Purchases",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResolvedBy",
                table: "Purchases",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ChapterFinishRequests",
                columns: table => new
                {
                    FinishRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorldId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RecapVersion = table.Column<long>(type: "bigint", nullable: false),
                    RecapHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RequestedByParticipantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SecondAgreedByParticipantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RecapSnapshotJson = table.Column<string>(type: "text", nullable: false),
                    RequestedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChapterFinishRequests", x => x.FinishRequestId);
                    table.ForeignKey(
                        name: "FK_ChapterFinishRequests_Worlds_WorldId",
                        column: x => x.WorldId,
                        principalTable: "Worlds",
                        principalColumn: "WorldId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ChapterKeepsakes",
                columns: table => new
                {
                    KeepsakeId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorldId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    FinalVersion = table.Column<long>(type: "bigint", nullable: false),
                    FinalStateHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Balance = table.Column<long>(type: "bigint", nullable: false),
                    InventorySnapshotJson = table.Column<string>(type: "text", nullable: false),
                    TitleRu = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    TitleEn = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ThumbnailReference = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChapterKeepsakes", x => x.KeepsakeId);
                    table.ForeignKey(
                        name: "FK_ChapterKeepsakes_Worlds_WorldId",
                        column: x => x.WorldId,
                        principalTable: "Worlds",
                        principalColumn: "WorldId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SyntheticPairInvitations",
                columns: table => new
                {
                    InvitationId = table.Column<Guid>(type: "uuid", nullable: false),
                    InviterUserName = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    InviteeUserName = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PairKey = table.Column<string>(type: "character varying(65)", maxLength: 65, nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ScenarioDefinitionId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ScenarioDefinitionVersion = table.Column<int>(type: "integer", nullable: false),
                    InviterAdultConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    InviterPrivacyAcknowledged = table.Column<bool>(type: "boolean", nullable: false),
                    InviterPrivacyVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    InviterLocale = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    InviteeAdultConfirmed = table.Column<bool>(type: "boolean", nullable: true),
                    InviteePrivacyAcknowledged = table.Column<bool>(type: "boolean", nullable: true),
                    InviteePrivacyVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    InviteeLocale = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedWorldId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyntheticPairInvitations", x => x.InvitationId);
                    table.ForeignKey(
                        name: "FK_SyntheticPairInvitations_SyntheticUsers_InviteeUserName",
                        column: x => x.InviteeUserName,
                        principalTable: "SyntheticUsers",
                        principalColumn: "UserName",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SyntheticPairInvitations_SyntheticUsers_InviterUserName",
                        column: x => x.InviterUserName,
                        principalTable: "SyntheticUsers",
                        principalColumn: "UserName",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SyntheticPairInvitations_Worlds_CreatedWorldId",
                        column: x => x.CreatedWorldId,
                        principalTable: "Worlds",
                        principalColumn: "WorldId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WorldWishes",
                columns: table => new
                {
                    WorldId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ParticipantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SelectionIdsJson = table.Column<string>(type: "text", nullable: false),
                    ReserveBudget = table.Column<bool>(type: "boolean", nullable: false),
                    ReasonsJson = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DraftVersion = table.Column<long>(type: "bigint", nullable: false),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevealedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorldWishes", x => new { x.WorldId, x.ParticipantId });
                    table.ForeignKey(
                        name: "FK_WorldWishes_Worlds_WorldId",
                        column: x => x.WorldId,
                        principalTable: "Worlds",
                        principalColumn: "WorldId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorldParticipants_WorldId_Order",
                table: "WorldParticipants",
                columns: new[] { "WorldId", "Order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WorldParticipants_WorldId_ParticipantId",
                table: "WorldParticipants",
                columns: new[] { "WorldId", "ParticipantId" },
                unique: true,
                filter: "\"ParticipantId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Purchases_WorldId",
                table: "Purchases",
                column: "WorldId",
                unique: true,
                filter: "\"Status\" = 'pending'");

            migrationBuilder.CreateIndex(
                name: "IX_ChapterFinishRequests_WorldId",
                table: "ChapterFinishRequests",
                column: "WorldId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChapterKeepsakes_WorldId",
                table: "ChapterKeepsakes",
                column: "WorldId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SyntheticPairInvitations_CreatedWorldId",
                table: "SyntheticPairInvitations",
                column: "CreatedWorldId");

            migrationBuilder.CreateIndex(
                name: "IX_SyntheticPairInvitations_InviteeUserName",
                table: "SyntheticPairInvitations",
                column: "InviteeUserName");

            migrationBuilder.CreateIndex(
                name: "IX_SyntheticPairInvitations_InviterUserName",
                table: "SyntheticPairInvitations",
                column: "InviterUserName");

            migrationBuilder.CreateIndex(
                name: "IX_SyntheticPairInvitations_PairKey_ScenarioDefinitionId_Scena~",
                table: "SyntheticPairInvitations",
                columns: new[] { "PairKey", "ScenarioDefinitionId", "ScenarioDefinitionVersion" },
                unique: true,
                filter: "\"Status\" = 'pending'");

            migrationBuilder.CreateIndex(
                name: "IX_SyntheticPairInvitations_TokenHash",
                table: "SyntheticPairInvitations",
                column: "TokenHash",
                unique: true);

            const string firstHomeSnapshotJson = """{"$schema":"./scenario-v1.schema.json","scenarioId":"first-home","version":1,"title":{"ru":"Наш первый дом","en":"Our First Home"},"goal":{"ru":"Обустройте общий дом в своём темпе.","en":"Make a shared home at your own pace."},"narrator":{"arrival":{"ru":"Ключи у вас! В новой квартире пока только самое необходимое и несколько коробок. У вас 1 000 игровых монет. Что поможет каждому из вас почувствовать себя здесь дома?","en":"The keys are yours! The new apartment has only the basics and a few boxes. You have 1,000 game coins. What would make each of you feel at home?"},"completion":{"ru":"Ваш первый дом готов — таким, каким вы вместе решили его увидеть.","en":"Your first home is ready—the way you chose to make it together."}},"startingBalance":1000,"currency":"DV","maxWishes":2,"proposal":{"maxPending":1,"quantity":1,"expires":false},"items":[{"itemId":"bed","price":350,"name":{"ru":"Удобная кровать","en":"Comfortable bed"},"description":{"ru":"Обновляет спальное место.","en":"Upgrades the sleeping area."},"scenePosition":"sleeping-area","ordering":1},{"itemId":"sofa","price":300,"name":{"ru":"Диван","en":"Sofa for shared evenings"},"description":{"ru":"Обновляет место для отдыха вдвоём.","en":"Upgrades the shared sitting area."},"scenePosition":"sitting-area","ordering":2},{"itemId":"table-kitchen","price":200,"name":{"ru":"Стол и кухня","en":"Table and kitchen set"},"description":{"ru":"Обновляет место для еды.","en":"Upgrades the dining area."},"scenePosition":"dining-area","ordering":3},{"itemId":"game-console","price":400,"name":{"ru":"Игровая приставка","en":"Game console"},"description":{"ru":"Добавляет уголок для развлечений.","en":"Adds an entertainment corner."},"scenePosition":"entertainment-corner","ordering":4},{"itemId":"weekend-trip","price":450,"name":{"ru":"Поездка на выходные","en":"Weekend trip voucher"},"description":{"ru":"Добавляет открытку на доску воспоминаний; отдельной поездки в этой главе нет.","en":"Pins a postcard to the memory board; this slice does not include travel gameplay."},"scenePosition":"memory-board","ordering":5}],"reserve":{"itemId":"reserve","price":0,"name":{"ru":"Оставить в запасе","en":"Keep coins in reserve"},"description":{"ru":"Сохранить игровой бюджет намеренно; предмет в инвентарь не добавляется.","en":"Intentionally save the game budget; no inventory item is added."},"ordering":6},"reasonCodes":["comfort","fun-together","practical","i-like-it","save-for-later"]}""";

            migrationBuilder.InsertData(
                table: "Worlds",
                columns: new[]
                {
                    "WorldId",
                    "Version",
                    "ScenarioDefinitionId",
                    "ScenarioDefinitionVersion",
                    "ScenarioSnapshotHash",
                    "ScenarioSnapshotJson",
                    "Lifecycle",
                    "Budget",
                    "Currency",
                    "CreatedAtUtc",
                    "CompletedAtUtc",
                    "EndedAtUtc",
                    "EndedByParticipantId",
                },
                values: new object[]
                {
                    "first-home-alice-bob",
                    1L,
                    "first-home",
                    1,
                    "3b899b16c9a5c9c97a85ab8d585c836a66b5fdd0b3308ab681f24c20fa4e82c7",
                    firstHomeSnapshotJson,
                    "arrival",
                    1000L,
                    "DV",
                    new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero),
                    null,
                    null,
                    null,
                });

            migrationBuilder.InsertData(
                table: "WorldParticipants",
                columns: new[]
                {
                    "WorldId",
                    "UserName",
                    "ParticipantId",
                    "Order",
                    "DisplayNameRu",
                    "DisplayNameEn",
                    "MembershipStatus",
                    "ActiveConsentVersion",
                    "AdultConfirmed",
                    "PrivacyAcknowledged",
                    "PrivacyVersion",
                    "Locale",
                    "JoinedAtUtc",
                    "ExitedAtUtc",
                },
                values: new object[,]
                {
                    {
                        "first-home-alice-bob", "alice", "participant-alice", 0, "Алиса", "Alice",
                        "active", "consent-v1", true, true, "privacy-v1", "ru",
                        new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero), null,
                    },
                    {
                        "first-home-alice-bob", "bob", "participant-bob", 1, "Боб", "Bob",
                        "active", "consent-v1", true, true, "privacy-v1", "ru",
                        new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero), null,
                    },
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChapterFinishRequests");

            migrationBuilder.DropTable(
                name: "ChapterKeepsakes");

            migrationBuilder.DropTable(
                name: "SyntheticPairInvitations");

            migrationBuilder.DropTable(
                name: "WorldWishes");

            migrationBuilder.DeleteData(
                table: "Worlds",
                keyColumn: "WorldId",
                keyValue: "first-home-alice-bob");

            migrationBuilder.DropIndex(
                name: "IX_WorldParticipants_WorldId_Order",
                table: "WorldParticipants");

            migrationBuilder.DropIndex(
                name: "IX_WorldParticipants_WorldId_ParticipantId",
                table: "WorldParticipants");

            migrationBuilder.DropIndex(
                name: "IX_Purchases_WorldId",
                table: "Purchases");

            migrationBuilder.DropColumn(
                name: "CompletedAtUtc",
                table: "Worlds");

            migrationBuilder.DropColumn(
                name: "EndedAtUtc",
                table: "Worlds");

            migrationBuilder.DropColumn(
                name: "EndedByParticipantId",
                table: "Worlds");

            migrationBuilder.DropColumn(
                name: "Lifecycle",
                table: "Worlds");

            migrationBuilder.DropColumn(
                name: "ScenarioDefinitionId",
                table: "Worlds");

            migrationBuilder.DropColumn(
                name: "ScenarioDefinitionVersion",
                table: "Worlds");

            migrationBuilder.DropColumn(
                name: "ScenarioSnapshotHash",
                table: "Worlds");

            migrationBuilder.DropColumn(
                name: "ScenarioSnapshotJson",
                table: "Worlds");

            migrationBuilder.DropColumn(
                name: "ActiveConsentVersion",
                table: "WorldParticipants");

            migrationBuilder.DropColumn(
                name: "AdultConfirmed",
                table: "WorldParticipants");

            migrationBuilder.DropColumn(
                name: "ExitedAtUtc",
                table: "WorldParticipants");

            migrationBuilder.DropColumn(
                name: "JoinedAtUtc",
                table: "WorldParticipants");

            migrationBuilder.DropColumn(
                name: "Locale",
                table: "WorldParticipants");

            migrationBuilder.DropColumn(
                name: "MembershipStatus",
                table: "WorldParticipants");

            migrationBuilder.DropColumn(
                name: "ParticipantId",
                table: "WorldParticipants");

            migrationBuilder.DropColumn(
                name: "PrivacyAcknowledged",
                table: "WorldParticipants");

            migrationBuilder.DropColumn(
                name: "PrivacyVersion",
                table: "WorldParticipants");

            migrationBuilder.DropColumn(
                name: "ExpectedWorldVersion",
                table: "Purchases");

            migrationBuilder.DropColumn(
                name: "Resolution",
                table: "Purchases");

            migrationBuilder.DropColumn(
                name: "ResolvedAtUtc",
                table: "Purchases");

            migrationBuilder.DropColumn(
                name: "ResolvedBy",
                table: "Purchases");

            migrationBuilder.AlterColumn<string>(
                name: "DisplayNameRu",
                table: "WorldParticipants",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<string>(
                name: "DisplayNameEn",
                table: "WorldParticipants",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100);
        }
    }
}
