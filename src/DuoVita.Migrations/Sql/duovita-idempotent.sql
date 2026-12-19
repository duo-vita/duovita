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
DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261219152143_IdempotencyScopingAndOutboxAttempts') THEN
    ALTER TABLE "OutboxEvents" ADD COLUMN IF NOT EXISTS "LastAttemptUtc" timestamp with time zone;
    ALTER TABLE "IdempotencyKeys" ADD COLUMN IF NOT EXISTS "Actor" character varying(32);
    ALTER TABLE "IdempotencyKeys" ADD COLUMN IF NOT EXISTS "RequestFingerprint" character varying(64);
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261219152143_IdempotencyScopingAndOutboxAttempts', '10.0.15');
    END IF;
END $EF$;
COMMIT;

