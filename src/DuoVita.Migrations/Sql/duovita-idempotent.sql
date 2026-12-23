CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219101816_Initial') THEN
    CREATE TABLE "IdempotencyKeys" (
        "WorldId" character varying(64) NOT NULL,
        "Operation" character varying(16) NOT NULL,
        "Key" character varying(128) NOT NULL,
        "ResponseJson" text NOT NULL,
        "StatusCode" integer NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_IdempotencyKeys" PRIMARY KEY ("WorldId", "Operation", "Key")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219101816_Initial') THEN
    CREATE TABLE "OutboxEvents" (
        "EventId" uuid NOT NULL,
        "WorldId" character varying(64) NOT NULL,
        "Type" character varying(32) NOT NULL,
        "PayloadJson" text NOT NULL,
        "OccurredAtUtc" timestamp with time zone NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "PublishedAtUtc" timestamp with time zone,
        "Attempts" integer NOT NULL,
        "LastError" text,
        CONSTRAINT "PK_OutboxEvents" PRIMARY KEY ("EventId")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219101816_Initial') THEN
    CREATE TABLE "Purchases" (
        "PurchaseId" uuid NOT NULL,
        "WorldId" character varying(64) NOT NULL,
        "ItemId" character varying(64) NOT NULL,
        "Quantity" integer NOT NULL,
        "UnitCost" bigint NOT NULL,
        "TotalCost" bigint NOT NULL,
        "Status" character varying(16) NOT NULL,
        "ProposedBy" character varying(32) NOT NULL,
        "ConfirmedBy" character varying(32),
        "Note" character varying(280),
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "ConfirmedAtUtc" timestamp with time zone,
        "Version" bigint NOT NULL,
        CONSTRAINT "PK_Purchases" PRIMARY KEY ("PurchaseId")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219101816_Initial') THEN
    CREATE TABLE "SyntheticUsers" (
        "UserName" character varying(32) NOT NULL,
        "DisplayNameRu" character varying(64) NOT NULL,
        "DisplayNameEn" character varying(64) NOT NULL,
        "Roles" character varying(64) NOT NULL,
        "WorldId" character varying(64),
        CONSTRAINT "PK_SyntheticUsers" PRIMARY KEY ("UserName")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219101816_Initial') THEN
    CREATE TABLE "Worlds" (
        "WorldId" character varying(64) NOT NULL,
        "Version" bigint NOT NULL,
        "Budget" bigint NOT NULL,
        "Currency" character varying(3) NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_Worlds" PRIMARY KEY ("WorldId")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219101816_Initial') THEN
    CREATE TABLE "WorldInventory" (
        "WorldId" character varying(64) NOT NULL,
        "ItemId" character varying(64) NOT NULL,
        "Quantity" integer NOT NULL,
        CONSTRAINT "PK_WorldInventory" PRIMARY KEY ("WorldId", "ItemId"),
        CONSTRAINT "FK_WorldInventory_Worlds_WorldId" FOREIGN KEY ("WorldId") REFERENCES "Worlds" ("WorldId") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219101816_Initial') THEN
    CREATE TABLE "WorldParticipants" (
        "WorldId" character varying(64) NOT NULL,
        "UserName" character varying(32) NOT NULL,
        "Order" integer NOT NULL,
        "DisplayNameRu" character varying(64) NOT NULL,
        "DisplayNameEn" character varying(64) NOT NULL,
        CONSTRAINT "PK_WorldParticipants" PRIMARY KEY ("WorldId", "UserName"),
        CONSTRAINT "FK_WorldParticipants_Worlds_WorldId" FOREIGN KEY ("WorldId") REFERENCES "Worlds" ("WorldId") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219101816_Initial') THEN
    CREATE INDEX "IX_OutboxEvents_PublishedAtUtc" ON "OutboxEvents" ("PublishedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219101816_Initial') THEN
    CREATE INDEX "IX_OutboxEvents_PublishedAtUtc_OccurredAtUtc" ON "OutboxEvents" ("PublishedAtUtc", "OccurredAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219101816_Initial') THEN
    CREATE INDEX "IX_Purchases_WorldId_CreatedAtUtc" ON "Purchases" ("WorldId", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219101816_Initial') THEN
    INSERT INTO "SyntheticUsers" ("UserName", "DisplayNameRu", "DisplayNameEn", "Roles", "WorldId")
    VALUES ('alice', 'Алиса', 'Alice', 'participant', 'demo-world-1');
    INSERT INTO "SyntheticUsers" ("UserName", "DisplayNameRu", "DisplayNameEn", "Roles", "WorldId")
    VALUES ('bob', 'Боб', 'Bob', 'participant', 'demo-world-1');
    INSERT INTO "SyntheticUsers" ("UserName", "DisplayNameRu", "DisplayNameEn", "Roles", "WorldId")
    VALUES ('mallory', 'Мэллори', 'Mallory', 'participant', NULL);
    INSERT INTO "SyntheticUsers" ("UserName", "DisplayNameRu", "DisplayNameEn", "Roles", "WorldId")
    VALUES ('admin', 'Админ', 'Admin', 'admin', NULL);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219101816_Initial') THEN
    INSERT INTO "Worlds" ("WorldId", "Version", "Budget", "Currency", "CreatedAtUtc")
    VALUES ('demo-world-1', 1, 1000, 'DV', TIMESTAMPTZ '2026-01-01T00:00:00+00:00');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219101816_Initial') THEN
    INSERT INTO "WorldParticipants" ("WorldId", "UserName", "Order", "DisplayNameRu", "DisplayNameEn")
    VALUES ('demo-world-1', 'alice', 0, 'Алиса', 'Alice');
    INSERT INTO "WorldParticipants" ("WorldId", "UserName", "Order", "DisplayNameRu", "DisplayNameEn")
    VALUES ('demo-world-1', 'bob', 1, 'Боб', 'Bob');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219101816_Initial') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261219101816_Initial', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219152143_IdempotencyScopingAndOutboxAttempts') THEN
    ALTER TABLE "OutboxEvents" ADD "LastAttemptUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219152143_IdempotencyScopingAndOutboxAttempts') THEN
    ALTER TABLE "IdempotencyKeys" ADD "Actor" character varying(32);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219152143_IdempotencyScopingAndOutboxAttempts') THEN
    ALTER TABLE "IdempotencyKeys" ADD "RequestFingerprint" character varying(64);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219152143_IdempotencyScopingAndOutboxAttempts') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261219152143_IdempotencyScopingAndOutboxAttempts', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "Worlds" ADD "CompletedAtUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "Worlds" ADD "EndedAtUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "Worlds" ADD "EndedByParticipantId" character varying(64);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "Worlds" ADD "Lifecycle" character varying(16);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "Worlds" ADD "ScenarioDefinitionId" character varying(64);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "Worlds" ADD "ScenarioDefinitionVersion" integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "Worlds" ADD "ScenarioSnapshotHash" character varying(64);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "Worlds" ADD "ScenarioSnapshotJson" text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "WorldParticipants" ALTER COLUMN "DisplayNameRu" TYPE character varying(100);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "WorldParticipants" ALTER COLUMN "DisplayNameEn" TYPE character varying(100);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "WorldParticipants" ADD "ActiveConsentVersion" character varying(64);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "WorldParticipants" ADD "AdultConfirmed" boolean;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "WorldParticipants" ADD "ExitedAtUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "WorldParticipants" ADD "JoinedAtUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "WorldParticipants" ADD "Locale" character varying(2);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "WorldParticipants" ADD "MembershipStatus" character varying(16);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "WorldParticipants" ADD "ParticipantId" character varying(64);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "WorldParticipants" ADD "PrivacyAcknowledged" boolean;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "WorldParticipants" ADD "PrivacyVersion" character varying(64);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "Purchases" ADD "ExpectedWorldVersion" bigint;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "Purchases" ADD "Resolution" character varying(16);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "Purchases" ADD "ResolvedAtUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    ALTER TABLE "Purchases" ADD "ResolvedBy" character varying(32);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    CREATE TABLE "ChapterFinishRequests" (
        "FinishRequestId" uuid NOT NULL,
        "WorldId" character varying(64) NOT NULL,
        "RecapVersion" bigint NOT NULL,
        "RecapHash" character varying(64) NOT NULL,
        "RequestedByParticipantId" character varying(64) NOT NULL,
        "SecondAgreedByParticipantId" character varying(64),
        "Status" character varying(16) NOT NULL,
        "RecapSnapshotJson" text NOT NULL,
        "RequestedAtUtc" timestamp with time zone NOT NULL,
        "ResolvedAtUtc" timestamp with time zone,
        CONSTRAINT "PK_ChapterFinishRequests" PRIMARY KEY ("FinishRequestId"),
        CONSTRAINT "FK_ChapterFinishRequests_Worlds_WorldId" FOREIGN KEY ("WorldId") REFERENCES "Worlds" ("WorldId") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    CREATE TABLE "ChapterKeepsakes" (
        "KeepsakeId" uuid NOT NULL,
        "WorldId" character varying(64) NOT NULL,
        "FinalVersion" bigint NOT NULL,
        "FinalStateHash" character varying(64) NOT NULL,
        "Balance" bigint NOT NULL,
        "InventorySnapshotJson" text NOT NULL,
        "TitleRu" character varying(1000) NOT NULL,
        "TitleEn" character varying(1000) NOT NULL,
        "ThumbnailReference" character varying(512) NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_ChapterKeepsakes" PRIMARY KEY ("KeepsakeId"),
        CONSTRAINT "FK_ChapterKeepsakes_Worlds_WorldId" FOREIGN KEY ("WorldId") REFERENCES "Worlds" ("WorldId") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    CREATE TABLE "SyntheticPairInvitations" (
        "InvitationId" uuid NOT NULL,
        "InviterUserName" character varying(32) NOT NULL,
        "InviteeUserName" character varying(32) NOT NULL,
        "PairKey" character varying(65) NOT NULL,
        "TokenHash" character varying(64) NOT NULL,
        "Status" character varying(16) NOT NULL,
        "ScenarioDefinitionId" character varying(64) NOT NULL,
        "ScenarioDefinitionVersion" integer NOT NULL,
        "InviterAdultConfirmed" boolean NOT NULL,
        "InviterPrivacyAcknowledged" boolean NOT NULL,
        "InviterPrivacyVersion" character varying(64) NOT NULL,
        "InviterLocale" character varying(2) NOT NULL,
        "InviteeAdultConfirmed" boolean,
        "InviteePrivacyAcknowledged" boolean,
        "InviteePrivacyVersion" character varying(64),
        "InviteeLocale" character varying(2),
        "ExpiresAtUtc" timestamp with time zone NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "ResolvedAtUtc" timestamp with time zone,
        "CreatedWorldId" character varying(64),
        CONSTRAINT "PK_SyntheticPairInvitations" PRIMARY KEY ("InvitationId"),
        CONSTRAINT "FK_SyntheticPairInvitations_SyntheticUsers_InviteeUserName" FOREIGN KEY ("InviteeUserName") REFERENCES "SyntheticUsers" ("UserName") ON DELETE RESTRICT,
        CONSTRAINT "FK_SyntheticPairInvitations_SyntheticUsers_InviterUserName" FOREIGN KEY ("InviterUserName") REFERENCES "SyntheticUsers" ("UserName") ON DELETE RESTRICT,
        CONSTRAINT "FK_SyntheticPairInvitations_Worlds_CreatedWorldId" FOREIGN KEY ("CreatedWorldId") REFERENCES "Worlds" ("WorldId") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    CREATE TABLE "WorldWishes" (
        "WorldId" character varying(64) NOT NULL,
        "ParticipantId" character varying(64) NOT NULL,
        "SelectionIdsJson" text NOT NULL,
        "ReserveBudget" boolean NOT NULL,
        "ReasonsJson" text NOT NULL,
        "Status" character varying(16) NOT NULL,
        "DraftVersion" bigint NOT NULL,
        "SubmittedAtUtc" timestamp with time zone,
        "RevealedAtUtc" timestamp with time zone,
        CONSTRAINT "PK_WorldWishes" PRIMARY KEY ("WorldId", "ParticipantId"),
        CONSTRAINT "FK_WorldWishes_Worlds_WorldId" FOREIGN KEY ("WorldId") REFERENCES "Worlds" ("WorldId") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    CREATE UNIQUE INDEX "IX_WorldParticipants_WorldId_Order" ON "WorldParticipants" ("WorldId", "Order");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    CREATE UNIQUE INDEX "IX_WorldParticipants_WorldId_ParticipantId" ON "WorldParticipants" ("WorldId", "ParticipantId") WHERE "ParticipantId" IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    CREATE UNIQUE INDEX "IX_Purchases_WorldId" ON "Purchases" ("WorldId") WHERE "Status" = 'pending';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    CREATE UNIQUE INDEX "IX_ChapterFinishRequests_WorldId" ON "ChapterFinishRequests" ("WorldId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    CREATE UNIQUE INDEX "IX_ChapterKeepsakes_WorldId" ON "ChapterKeepsakes" ("WorldId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    CREATE INDEX "IX_SyntheticPairInvitations_CreatedWorldId" ON "SyntheticPairInvitations" ("CreatedWorldId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    CREATE INDEX "IX_SyntheticPairInvitations_InviteeUserName" ON "SyntheticPairInvitations" ("InviteeUserName");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    CREATE INDEX "IX_SyntheticPairInvitations_InviterUserName" ON "SyntheticPairInvitations" ("InviterUserName");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    CREATE UNIQUE INDEX "IX_SyntheticPairInvitations_PairKey_ScenarioDefinitionId_Scena~" ON "SyntheticPairInvitations" ("PairKey", "ScenarioDefinitionId", "ScenarioDefinitionVersion") WHERE "Status" = 'pending';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    CREATE UNIQUE INDEX "IX_SyntheticPairInvitations_TokenHash" ON "SyntheticPairInvitations" ("TokenHash");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    INSERT INTO "Worlds" ("WorldId", "Version", "ScenarioDefinitionId", "ScenarioDefinitionVersion", "ScenarioSnapshotHash", "ScenarioSnapshotJson", "Lifecycle", "Budget", "Currency", "CreatedAtUtc", "CompletedAtUtc", "EndedAtUtc", "EndedByParticipantId")
    VALUES ('first-home-alice-bob', 1, 'first-home', 1, '3b899b16c9a5c9c97a85ab8d585c836a66b5fdd0b3308ab681f24c20fa4e82c7', '{"$schema":"./scenario-v1.schema.json","scenarioId":"first-home","version":1,"title":{"ru":"Наш первый дом","en":"Our First Home"},"goal":{"ru":"Обустройте общий дом в своём темпе.","en":"Make a shared home at your own pace."},"narrator":{"arrival":{"ru":"Ключи у вас! В новой квартире пока только самое необходимое и несколько коробок. У вас 1 000 игровых монет. Что поможет каждому из вас почувствовать себя здесь дома?","en":"The keys are yours! The new apartment has only the basics and a few boxes. You have 1,000 game coins. What would make each of you feel at home?"},"completion":{"ru":"Ваш первый дом готов — таким, каким вы вместе решили его увидеть.","en":"Your first home is ready—the way you chose to make it together."}},"startingBalance":1000,"currency":"DV","maxWishes":2,"proposal":{"maxPending":1,"quantity":1,"expires":false},"items":[{"itemId":"bed","price":350,"name":{"ru":"Удобная кровать","en":"Comfortable bed"},"description":{"ru":"Обновляет спальное место.","en":"Upgrades the sleeping area."},"scenePosition":"sleeping-area","ordering":1},{"itemId":"sofa","price":300,"name":{"ru":"Диван","en":"Sofa for shared evenings"},"description":{"ru":"Обновляет место для отдыха вдвоём.","en":"Upgrades the shared sitting area."},"scenePosition":"sitting-area","ordering":2},{"itemId":"table-kitchen","price":200,"name":{"ru":"Стол и кухня","en":"Table and kitchen set"},"description":{"ru":"Обновляет место для еды.","en":"Upgrades the dining area."},"scenePosition":"dining-area","ordering":3},{"itemId":"game-console","price":400,"name":{"ru":"Игровая приставка","en":"Game console"},"description":{"ru":"Добавляет уголок для развлечений.","en":"Adds an entertainment corner."},"scenePosition":"entertainment-corner","ordering":4},{"itemId":"weekend-trip","price":450,"name":{"ru":"Поездка на выходные","en":"Weekend trip voucher"},"description":{"ru":"Добавляет открытку на доску воспоминаний; отдельной поездки в этой главе нет.","en":"Pins a postcard to the memory board; this slice does not include travel gameplay."},"scenePosition":"memory-board","ordering":5}],"reserve":{"itemId":"reserve","price":0,"name":{"ru":"Оставить в запасе","en":"Keep coins in reserve"},"description":{"ru":"Сохранить игровой бюджет намеренно; предмет в инвентарь не добавляется.","en":"Intentionally save the game budget; no inventory item is added."},"ordering":6},"reasonCodes":["comfort","fun-together","practical","i-like-it","save-for-later"]}', 'arrival', 1000, 'DV', TIMESTAMPTZ '2026-01-02T00:00:00+00:00', NULL, NULL, NULL);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    INSERT INTO "WorldParticipants" ("WorldId", "UserName", "ParticipantId", "Order", "DisplayNameRu", "DisplayNameEn", "MembershipStatus", "ActiveConsentVersion", "AdultConfirmed", "PrivacyAcknowledged", "PrivacyVersion", "Locale", "JoinedAtUtc", "ExitedAtUtc")
    VALUES ('first-home-alice-bob', 'alice', 'participant-alice', 0, 'Алиса', 'Alice', 'active', 'consent-v1', TRUE, TRUE, 'privacy-v1', 'ru', TIMESTAMPTZ '2026-01-02T00:00:00+00:00', NULL);
    INSERT INTO "WorldParticipants" ("WorldId", "UserName", "ParticipantId", "Order", "DisplayNameRu", "DisplayNameEn", "MembershipStatus", "ActiveConsentVersion", "AdultConfirmed", "PrivacyAcknowledged", "PrivacyVersion", "Locale", "JoinedAtUtc", "ExitedAtUtc")
    VALUES ('first-home-alice-bob', 'bob', 'participant-bob', 1, 'Боб', 'Bob', 'active', 'consent-v1', TRUE, TRUE, 'privacy-v1', 'ru', TIMESTAMPTZ '2026-01-02T00:00:00+00:00', NULL);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222103023_FirstPlayableChapterPersistence') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261222103023_FirstPlayableChapterPersistence', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222112037_ExpandIdempotencyOperation') THEN
    ALTER TABLE "IdempotencyKeys" ALTER COLUMN "Operation" TYPE character varying(64);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222112037_ExpandIdempotencyOperation') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261222112037_ExpandIdempotencyOperation', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222222000_AcceptancePairFixture') THEN
    DO $EF$
    BEGIN
        INSERT INTO "SyntheticUsers" ("UserName", "DisplayNameRu", "DisplayNameEn", "Roles", "WorldId")
        VALUES ('pm-alice', 'ПМ-Алиса', 'PM-Alice', 'participant', NULL)
        ON CONFLICT ("UserName") DO NOTHING;
        INSERT INTO "SyntheticUsers" ("UserName", "DisplayNameRu", "DisplayNameEn", "Roles", "WorldId")
        VALUES ('pm-bob', 'ПМ-Боб', 'PM-Bob', 'participant', NULL)
        ON CONFLICT ("UserName") DO NOTHING;
    END $EF$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222222000_AcceptancePairFixture') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261222222000_AcceptancePairFixture', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222222145_AddChapterCommunication') THEN
    ALTER TABLE "Worlds" ADD "ContactPreventedAtUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222222145_AddChapterCommunication') THEN
    CREATE TABLE "ChapterMessages" (
        "MessageId" uuid NOT NULL,
        "WorldId" character varying(64) NOT NULL,
        "Seq" bigint NOT NULL,
        "SenderUserName" character varying(32) NOT NULL,
        "SenderParticipantId" character varying(64) NOT NULL,
        "Body" character varying(600) NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_ChapterMessages" PRIMARY KEY ("MessageId"),
        CONSTRAINT "FK_ChapterMessages_Worlds_WorldId" FOREIGN KEY ("WorldId") REFERENCES "Worlds" ("WorldId") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222222145_AddChapterCommunication') THEN
    CREATE TABLE "ChapterReports" (
        "ReportId" uuid NOT NULL,
        "WorldId" character varying(64) NOT NULL,
        "ReporterUserName" character varying(32) NOT NULL,
        "ReporterParticipantId" character varying(64) NOT NULL,
        "ReasonCode" character varying(32) NOT NULL,
        "MessageIdsJson" text NOT NULL,
        "Status" character varying(16) NOT NULL,
        "DecisionNote" character varying(2000),
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "ResolvedAtUtc" timestamp with time zone,
        "ResolvedBy" character varying(32),
        CONSTRAINT "PK_ChapterReports" PRIMARY KEY ("ReportId")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222222145_AddChapterCommunication') THEN
    CREATE TABLE "OperatorAuditEntries" (
        "AuditEntryId" uuid NOT NULL,
        "ActorUserName" character varying(32) NOT NULL,
        "Action" character varying(64) NOT NULL,
        "SubjectId" character varying(64) NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_OperatorAuditEntries" PRIMARY KEY ("AuditEntryId")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222222145_AddChapterCommunication') THEN
    CREATE INDEX "IX_ChapterMessages_CreatedAtUtc" ON "ChapterMessages" ("CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222222145_AddChapterCommunication') THEN
    CREATE UNIQUE INDEX "IX_ChapterMessages_WorldId_Seq" ON "ChapterMessages" ("WorldId", "Seq");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222222145_AddChapterCommunication') THEN
    CREATE INDEX "IX_ChapterReports_ReporterUserName_CreatedAtUtc" ON "ChapterReports" ("ReporterUserName", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222222145_AddChapterCommunication') THEN
    CREATE INDEX "IX_ChapterReports_Status" ON "ChapterReports" ("Status");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222222145_AddChapterCommunication') THEN
    CREATE INDEX "IX_ChapterReports_WorldId_CreatedAtUtc" ON "ChapterReports" ("WorldId", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222222145_AddChapterCommunication') THEN
    CREATE INDEX "IX_OperatorAuditEntries_CreatedAtUtc" ON "OperatorAuditEntries" ("CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222222145_AddChapterCommunication') THEN
    CREATE INDEX "IX_OperatorAuditEntries_SubjectId_CreatedAtUtc" ON "OperatorAuditEntries" ("SubjectId", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222222145_AddChapterCommunication') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261222222145_AddChapterCommunication', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    CREATE TABLE "PairProgress" (
        "PairKey" character varying(65) NOT NULL,
        "SequenceId" character varying(64) NOT NULL,
        "SequenceVersion" integer NOT NULL,
        "Status" character varying(16) NOT NULL,
        "CurrentChapterId" character varying(64),
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_PairProgress" PRIMARY KEY ("PairKey")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    CREATE TABLE "PairTransitions" (
        "TransitionKey" character varying(256) NOT NULL,
        "PairKey" character varying(65) NOT NULL,
        "SequenceId" character varying(64) NOT NULL,
        "SequenceVersion" integer NOT NULL,
        "FromChapterId" character varying(64) NOT NULL,
        "FromScenarioDefinitionId" character varying(64) NOT NULL,
        "NextPosition" integer NOT NULL,
        "NextScenarioDefinitionId" character varying(64),
        "ResultState" character varying(32) NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_PairTransitions" PRIMARY KEY ("TransitionKey")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    CREATE TABLE "ReminderDeliveries" (
        "DeliveryId" uuid NOT NULL,
        "ParticipantUserName" character varying(32) NOT NULL,
        "PairKey" character varying(65) NOT NULL,
        "ChapterId" character varying(64) NOT NULL,
        "PendingItemId" character varying(128) NOT NULL,
        "Kind" character varying(32) NOT NULL,
        "MessageKey" character varying(64) NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_ReminderDeliveries" PRIMARY KEY ("DeliveryId")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    CREATE TABLE "ReminderSchedules" (
        "ScheduleId" uuid NOT NULL,
        "PairKey" character varying(65) NOT NULL,
        "ChapterId" character varying(64) NOT NULL,
        "PendingItemId" character varying(128) NOT NULL,
        "Kind" character varying(32) NOT NULL,
        "ParticipantUserName" character varying(32) NOT NULL,
        "DueUtc" timestamp with time zone NOT NULL,
        "NextDueUtc" timestamp with time zone NOT NULL,
        "State" character varying(16) NOT NULL,
        "SuppressionReason" character varying(32),
        "DeliveryAttempts" integer NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "DeliveredAtUtc" timestamp with time zone,
        CONSTRAINT "PK_ReminderSchedules" PRIMARY KEY ("ScheduleId")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    CREATE TABLE "ReminderSettings" (
        "UserName" character varying(32) NOT NULL,
        "OptIn" boolean NOT NULL,
        "IanaTimeZone" character varying(64),
        "QuietStartMinutes" integer,
        "QuietEndMinutes" integer,
        "CapPerPendingItem" integer NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_ReminderSettings" PRIMARY KEY ("UserName")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    CREATE TABLE "ScenarioSequences" (
        "SequenceId" character varying(64) NOT NULL,
        "Version" integer NOT NULL,
        "Status" character varying(16) NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_ScenarioSequences" PRIMARY KEY ("SequenceId", "Version")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    CREATE TABLE "ScenarioSequenceEntries" (
        "SequenceId" character varying(64) NOT NULL,
        "SequenceVersion" integer NOT NULL,
        "Position" integer NOT NULL,
        "ScenarioDefinitionId" character varying(64) NOT NULL,
        "ScenarioDefinitionVersion" integer NOT NULL,
        "SnapshotHash" character varying(64) NOT NULL,
        CONSTRAINT "PK_ScenarioSequenceEntries" PRIMARY KEY ("SequenceId", "SequenceVersion", "Position"),
        CONSTRAINT "FK_ScenarioSequenceEntries_ScenarioSequences_SequenceId_Sequen~" FOREIGN KEY ("SequenceId", "SequenceVersion") REFERENCES "ScenarioSequences" ("SequenceId", "Version") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    CREATE INDEX "IX_PairTransitions_PairKey_CreatedAtUtc" ON "PairTransitions" ("PairKey", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    CREATE INDEX "IX_ReminderDeliveries_ParticipantUserName_CreatedAtUtc" ON "ReminderDeliveries" ("ParticipantUserName", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    CREATE UNIQUE INDEX "IX_ReminderDeliveries_ParticipantUserName_PendingItemId_Kind" ON "ReminderDeliveries" ("ParticipantUserName", "PendingItemId", "Kind");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    CREATE INDEX "IX_ReminderSchedules_NextDueUtc_State" ON "ReminderSchedules" ("NextDueUtc", "State");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    CREATE INDEX "IX_ReminderSchedules_PairKey" ON "ReminderSchedules" ("PairKey");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    CREATE UNIQUE INDEX "IX_ReminderSchedules_ParticipantUserName_PendingItemId_Kind" ON "ReminderSchedules" ("ParticipantUserName", "PendingItemId", "Kind");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    CREATE UNIQUE INDEX "IX_ScenarioSequenceEntries_SequenceId_SequenceVersion_Scenario~" ON "ScenarioSequenceEntries" ("SequenceId", "SequenceVersion", "ScenarioDefinitionId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    INSERT INTO "ScenarioSequences" ("SequenceId", "Version", "Status", "CreatedAtUtc")
    VALUES ('core-v1', 1, 'approved', TIMESTAMPTZ '2026-01-01T00:00:00+00:00');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    INSERT INTO "ScenarioSequenceEntries" ("SequenceId", "SequenceVersion", "Position", "ScenarioDefinitionId", "ScenarioDefinitionVersion", "SnapshotHash")
    VALUES ('core-v1', 1, 1, 'first-home', 1, '3b899b16c9a5c9c97a85ab8d585c836a66b5fdd0b3308ab681f24c20fa4e82c7');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222225552_AddProgressionReminders') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261222225552_AddProgressionReminders', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222234231_AddFeedbackMeasurement') THEN
    CREATE TABLE "ChapterFeedbackAnswers" (
        "AnswerId" uuid NOT NULL,
        "ChapterId" character varying(64) NOT NULL,
        "ParticipantRef" character varying(64) NOT NULL,
        "Choice" character varying(16) NOT NULL,
        "SubmittedAtUtc" timestamp with time zone NOT NULL,
        "RetentionClosesAtUtc" timestamp with time zone NOT NULL,
        "SupersededAtUtc" timestamp with time zone,
        "SupersededPrevious" boolean NOT NULL,
        "IdempotencyKey" character varying(128) NOT NULL,
        CONSTRAINT "PK_ChapterFeedbackAnswers" PRIMARY KEY ("AnswerId")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222234231_AddFeedbackMeasurement') THEN
    CREATE TABLE "ProductEvents" (
        "EventId" uuid NOT NULL,
        "IdempotencyKey" character varying(128) NOT NULL,
        "ChapterId" character varying(64),
        "EventName" character varying(64) NOT NULL,
        "ParticipantRef" character varying(64),
        "OccurredAtUtc" timestamp with time zone NOT NULL,
        "OccurredDayUtc" date NOT NULL,
        "PayloadJson" text NOT NULL,
        CONSTRAINT "PK_ProductEvents" PRIMARY KEY ("EventId")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222234231_AddFeedbackMeasurement') THEN
    CREATE UNIQUE INDEX "IX_ChapterFeedbackAnswers_ChapterId_ParticipantRef" ON "ChapterFeedbackAnswers" ("ChapterId", "ParticipantRef") WHERE "SupersededAtUtc" IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222234231_AddFeedbackMeasurement') THEN
    CREATE UNIQUE INDEX "IX_ChapterFeedbackAnswers_ChapterId_ParticipantRef_Idempotency~" ON "ChapterFeedbackAnswers" ("ChapterId", "ParticipantRef", "IdempotencyKey");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222234231_AddFeedbackMeasurement') THEN
    CREATE INDEX "IX_ChapterFeedbackAnswers_ChapterId_SubmittedAtUtc" ON "ChapterFeedbackAnswers" ("ChapterId", "SubmittedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222234231_AddFeedbackMeasurement') THEN
    CREATE INDEX "IX_ProductEvents_ChapterId" ON "ProductEvents" ("ChapterId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222234231_AddFeedbackMeasurement') THEN
    CREATE INDEX "IX_ProductEvents_EventName_OccurredDayUtc" ON "ProductEvents" ("EventName", "OccurredDayUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222234231_AddFeedbackMeasurement') THEN
    CREATE UNIQUE INDEX "IX_ProductEvents_IdempotencyKey" ON "ProductEvents" ("IdempotencyKey");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222234231_AddFeedbackMeasurement') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261222234231_AddFeedbackMeasurement', '10.0.16');
    END IF;
END $EF$;
COMMIT;

