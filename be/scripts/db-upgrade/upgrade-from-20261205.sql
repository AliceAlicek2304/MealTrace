START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    ALTER TABLE "ServedDishes" DROP CONSTRAINT "CK_ServedDishes_ServedPortions_Positive";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    ALTER TABLE "ServingVersions" ADD "CookedPortions" integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    ALTER TABLE "ServingVersions" ADD "MealServedPortions" integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    ALTER TABLE "ServingVersions" ADD "VarianceReason" character varying(500);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    ALTER TABLE "ServedDishes" ADD "DishCookedPortions" integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    ALTER TABLE "PortionAmendmentResolutions" ADD "Outcome" character varying(24) NOT NULL DEFAULT 'REJECTED';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    UPDATE "PortionAmendmentResolutions" SET "Outcome" = CASE WHEN "Approved" = TRUE THEN 'APPROVED' ELSE 'REJECTED' END;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    CREATE TABLE "KitchenPreparationLocks" (
        "Id" uuid NOT NULL,
        "MealDayId" uuid NOT NULL,
        "ClassId" uuid,
        "SettlementId" uuid,
        "SnapshotToken" character varying(64) NOT NULL,
        "LockedAt" timestamp with time zone NOT NULL,
        "LockedByUserId" uuid NOT NULL,
        "LockedByName" character varying(256),
        "Note" character varying(500),
        CONSTRAINT "PK_KitchenPreparationLocks" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_KitchenPreparationLocks_Classes_ClassId" FOREIGN KEY ("ClassId") REFERENCES "Classes" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_KitchenPreparationLocks_MealDays_MealDayId" FOREIGN KEY ("MealDayId") REFERENCES "MealDays" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_KitchenPreparationLocks_PortionSettlements_SettlementId" FOREIGN KEY ("SettlementId") REFERENCES "PortionSettlements" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    ALTER TABLE "ServingVersions" ADD CONSTRAINT "CK_ServingVersions_CookedPortions_Positive" CHECK ("CookedPortions" IS NULL OR "CookedPortions" > 0);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    ALTER TABLE "ServingVersions" ADD CONSTRAINT "CK_ServingVersions_MealServedPortions_NonNegative" CHECK ("MealServedPortions" IS NULL OR "MealServedPortions" >= 0);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    ALTER TABLE "ServedDishes" ADD CONSTRAINT "CK_ServedDishes_DishCookedPortions_Positive" CHECK ("DishCookedPortions" IS NULL OR "DishCookedPortions" > 0);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    ALTER TABLE "ServedDishes" ADD CONSTRAINT "CK_ServedDishes_ServedPortions_NonNegative" CHECK ("ServedPortions" >= 0);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    ALTER TABLE "PortionAmendmentResolutions" ADD CONSTRAINT "CK_PortionAmendmentResolutions_Approved_Outcome_Consistent" CHECK (("Approved" = TRUE AND "Outcome" = 'APPROVED') OR ("Approved" = FALSE AND "Outcome" IN ('REJECTED', 'EXPIRED')));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    ALTER TABLE "PortionAmendmentResolutions" ADD CONSTRAINT "CK_PortionAmendmentResolutions_Outcome" CHECK ("Outcome" IN ('APPROVED', 'REJECTED', 'EXPIRED'));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    CREATE INDEX "IX_KitchenPreparationLocks_ClassId" ON "KitchenPreparationLocks" ("ClassId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    CREATE UNIQUE INDEX "IX_KitchenPreparationLocks_MealDayId" ON "KitchenPreparationLocks" ("MealDayId") WHERE "ClassId" IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    CREATE UNIQUE INDEX "IX_KitchenPreparationLocks_MealDayId_ClassId" ON "KitchenPreparationLocks" ("MealDayId", "ClassId") WHERE "ClassId" IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    CREATE INDEX "IX_KitchenPreparationLocks_SettlementId" ON "KitchenPreparationLocks" ("SettlementId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261218160323_Wf0304ServingAndPreparationLock', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224122510_KitchenFoodSamples') THEN
    CREATE TABLE "FoodSamples" (
        "Id" uuid NOT NULL,
        "Code" text NOT NULL,
        "ServedDishId" uuid NOT NULL,
        "DishName" text NOT NULL,
        "ClassName" text NOT NULL,
        "TakenById" uuid NOT NULL,
        "TakenBy" text NOT NULL,
        "TakenAt" timestamp with time zone NOT NULL,
        "ReceivedAt" timestamp with time zone NOT NULL,
        "Quantity" numeric NOT NULL,
        "Unit" text NOT NULL,
        "Location" text NOT NULL,
        "Note" text,
        "DisposedAt" timestamp with time zone,
        "DisposedById" uuid,
        "DisposedBy" text,
        "DisposalReason" text,
        "Revision" integer NOT NULL,
        CONSTRAINT "PK_FoodSamples" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_FoodSamples_ServedDishes_ServedDishId" FOREIGN KEY ("ServedDishId") REFERENCES "ServedDishes" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224122510_KitchenFoodSamples') THEN
    CREATE TABLE "FoodSamplePhotos" (
        "Id" uuid NOT NULL,
        "FoodSampleId" uuid NOT NULL,
        "UploadedById" uuid NOT NULL,
        "CapturedAt" timestamp with time zone NOT NULL,
        "ReceivedAt" timestamp with time zone NOT NULL,
        "OriginalHash" text NOT NULL,
        "ContentType" text NOT NULL,
        "ObjectKey" text NOT NULL,
        "ServedHash" text NOT NULL,
        CONSTRAINT "PK_FoodSamplePhotos" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_FoodSamplePhotos_FoodSamples_FoodSampleId" FOREIGN KEY ("FoodSampleId") REFERENCES "FoodSamples" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224122510_KitchenFoodSamples') THEN
    CREATE INDEX "IX_FoodSamplePhotos_FoodSampleId" ON "FoodSamplePhotos" ("FoodSampleId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224122510_KitchenFoodSamples') THEN
    CREATE UNIQUE INDEX "IX_FoodSamples_Code" ON "FoodSamples" ("Code");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224122510_KitchenFoodSamples') THEN
    CREATE INDEX "IX_FoodSamples_ServedDishId" ON "FoodSamples" ("ServedDishId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224122510_KitchenFoodSamples') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224122510_KitchenFoodSamples', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224125340_CookingPreparations') THEN
    CREATE TABLE "CookingPreparations" (
        "Id" uuid NOT NULL,
        "MealDayId" uuid NOT NULL,
        "ClassId" uuid NOT NULL,
        "MenuVersionId" uuid NOT NULL,
        "SettlementId" uuid NOT NULL,
        "Revision" integer NOT NULL,
        "DishesJson" text NOT NULL,
        "RecordedByUserId" uuid NOT NULL,
        "RecordedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_CookingPreparations" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_CookingPreparations_Classes_ClassId" FOREIGN KEY ("ClassId") REFERENCES "Classes" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_CookingPreparations_MealDays_MealDayId" FOREIGN KEY ("MealDayId") REFERENCES "MealDays" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_CookingPreparations_MenuVersions_MenuVersionId" FOREIGN KEY ("MenuVersionId") REFERENCES "MenuVersions" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_CookingPreparations_PortionSettlements_SettlementId" FOREIGN KEY ("SettlementId") REFERENCES "PortionSettlements" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224125340_CookingPreparations') THEN
    CREATE INDEX "IX_CookingPreparations_ClassId" ON "CookingPreparations" ("ClassId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224125340_CookingPreparations') THEN
    CREATE UNIQUE INDEX "IX_CookingPreparations_MealDayId_ClassId_Revision" ON "CookingPreparations" ("MealDayId", "ClassId", "Revision");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224125340_CookingPreparations') THEN
    CREATE INDEX "IX_CookingPreparations_MenuVersionId" ON "CookingPreparations" ("MenuVersionId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224125340_CookingPreparations') THEN
    CREATE INDEX "IX_CookingPreparations_SettlementId" ON "CookingPreparations" ("SettlementId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224125340_CookingPreparations') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224125340_CookingPreparations', '8.0.11');
    END IF;
END $EF$;
COMMIT;

