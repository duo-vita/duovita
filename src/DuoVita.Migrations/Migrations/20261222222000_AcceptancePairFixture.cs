using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DuoVita.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class AcceptancePairFixture : Migration
    {
        /// <inheritdoc />
            /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Product-acceptance fixture (PM review of PR #57): a dedicated, resettable synthetic
        // pair (pm-alice/pm-bob) for an independent end-to-end acceptance run on the test stand.
        // The shared demo pair (alice/bob) keeps its already-played chapter; the acceptance pair
        // has no pre-seeded chapter or invitation, so the reviewer drives the full flow itself:
        // pm-alice issues a real invitation, pm-bob accepts, and a fresh disposable chapter
        // (first-home-<guid>) is created by the normal acceptance path.
        migrationBuilder.Sql("""
            DO $EF$
            BEGIN
                INSERT INTO "SyntheticUsers" ("UserName", "DisplayNameRu", "DisplayNameEn", "Roles", "WorldId")
                VALUES ('pm-alice', 'ПМ-Алиса', 'PM-Alice', 'participant', NULL)
                ON CONFLICT ("UserName") DO NOTHING;
                INSERT INTO "SyntheticUsers" ("UserName", "DisplayNameRu", "DisplayNameEn", "Roles", "WorldId")
                VALUES ('pm-bob', 'ПМ-Боб', 'PM-Bob', 'participant', NULL)
                ON CONFLICT ("UserName") DO NOTHING;
            END $EF$;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Removes the acceptance pair and every chapter world the pair created.
        migrationBuilder.Sql("""
            DO $EF$
            BEGIN
                IF EXISTS (SELECT 1 FROM "SyntheticUsers" WHERE "UserName" IN ('pm-alice', 'pm-bob')) THEN
                    DELETE FROM "WorldWishes" WHERE "WorldId" IN (
                        SELECT w."WorldId" FROM "Worlds" w
                        JOIN "WorldParticipants" p ON p."WorldId" = w."WorldId"
                        WHERE w."ScenarioDefinitionId" = 'first-home'
                          AND p."UserName" IN ('pm-alice', 'pm-bob'));
                    DELETE FROM "ChapterFinishRequests" WHERE "WorldId" IN (
                        SELECT w."WorldId" FROM "Worlds" w
                        JOIN "WorldParticipants" p ON p."WorldId" = w."WorldId"
                        WHERE w."ScenarioDefinitionId" = 'first-home'
                          AND p."UserName" IN ('pm-alice', 'pm-bob'));
                    DELETE FROM "ChapterKeepsakes" WHERE "WorldId" IN (
                        SELECT w."WorldId" FROM "Worlds" w
                        JOIN "WorldParticipants" p ON p."WorldId" = w."WorldId"
                        WHERE w."ScenarioDefinitionId" = 'first-home'
                          AND p."UserName" IN ('pm-alice', 'pm-bob'));
                    DELETE FROM "WorldInventory" WHERE "WorldId" IN (
                        SELECT w."WorldId" FROM "Worlds" w
                        JOIN "WorldParticipants" p ON p."WorldId" = w."WorldId"
                        WHERE w."ScenarioDefinitionId" = 'first-home'
                          AND p."UserName" IN ('pm-alice', 'pm-bob'));
                    DELETE FROM "Purchases" WHERE "WorldId" IN (
                        SELECT w."WorldId" FROM "Worlds" w
                        JOIN "WorldParticipants" p ON p."WorldId" = w."WorldId"
                        WHERE w."ScenarioDefinitionId" = 'first-home'
                          AND p."UserName" IN ('pm-alice', 'pm-bob'));
                    DELETE FROM "WorldParticipants" WHERE "WorldId" IN (
                        SELECT w."WorldId" FROM "Worlds" w
                        JOIN "WorldParticipants" p ON p."WorldId" = w."WorldId"
                        WHERE w."ScenarioDefinitionId" = 'first-home'
                          AND p."UserName" IN ('pm-alice', 'pm-bob'));
                    DELETE FROM "SyntheticPairInvitations" WHERE "PairKey" = 'pm-alice|pm-bob';
                    DELETE FROM "OutboxEvents" WHERE "WorldId" IN (
                        SELECT w."WorldId" FROM "Worlds" w
                        JOIN "WorldParticipants" p ON p."WorldId" = w."WorldId"
                        WHERE w."ScenarioDefinitionId" = 'first-home'
                          AND p."UserName" IN ('pm-alice', 'pm-bob'));
                    DELETE FROM "IdempotencyKeys" WHERE "WorldId" IN (
                        SELECT w."WorldId" FROM "Worlds" w
                        JOIN "WorldParticipants" p ON p."WorldId" = w."WorldId"
                        WHERE w."ScenarioDefinitionId" = 'first-home'
                          AND p."UserName" IN ('pm-alice', 'pm-bob'));
                    DELETE FROM "Worlds" WHERE "WorldId" IN (
                        SELECT w."WorldId" FROM "Worlds" w
                        JOIN "WorldParticipants" p ON p."WorldId" = w."WorldId"
                        WHERE w."ScenarioDefinitionId" = 'first-home'
                          AND p."UserName" IN ('pm-alice', 'pm-bob'));
                    DELETE FROM "SyntheticUsers" WHERE "UserName" IN ('pm-alice', 'pm-bob');
                END IF;
            END $EF$;
            """);
    }    }
}
