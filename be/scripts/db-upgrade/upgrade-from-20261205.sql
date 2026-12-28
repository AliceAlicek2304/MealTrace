-- Idempotent upgrade script for MealTrace PostgreSQL databases currently at:
--   20261205152119_MonthlyReportConcurrencyAndTriggerHardening
-- Target:
--   20261224125340_CookingPreparations
--
-- Prerequisites:
--   1. Back up the database (and evidence-photos folder) BEFORE running this script.
--   2. Run be/scripts/db-upgrade/pre-check.sql first and verify readiness_status is
--      READY_FROM_20261205, PARTIAL_UPGRADE_RESUME, or ALREADY_UP_TO_DATE.
--   3. Execute with: psql -X -v ON_ERROR_STOP=1 -f be/scripts/db-upgrade/upgrade-from-20261205.sql
--   4. Run be/scripts/db-upgrade/post-check.sql and verify overall_status = PASS.

DO $GUARD$
DECLARE
    v_schema text := current_schema();
    c_baseline_migrations CONSTANT text[] := ARRAY[
        '20260930031430_InitialCreate',
        '20260930035843_IdentityAndScopes',
        '20260930070224_CoreMealWorkflow',
        '20260930071648_WorkflowSettlementState',
        '20260930084157_PhoneAccountLogin',
        '20260930092631_RetireNutritionAndAccountingRoles',
        '20260930093628_AccountPasswordResetAudit',
        '20260930142728_StudentEnrollmentHistory',
        '20260930161118_MealExceptionAudit',
        '20260930165857_AcademicYearMealOptOut',
        '20261001114347_MealOperatingCalendar',
        '20261001122617_PortionAmendmentWorkflow',
        '20261006054822_BatchPortionAmendments',
        '20261009010829_ParentSignupWhatsAppOtp',
        '20261009054953_ParentChildLinkRequests',
        '20261009061038_ParentLinkRevocation',
        '20261009110136_StudentBirthAndGender',
        '20261009130125_StudentImportHistory',
        '20261012162538_KitchenSettlementAcknowledgement',
        '20261018172929_KitchenAcknowledgedSnapshot',
        '20261018173502_KitchenAcknowledgementUniqueness',
        '20261028090000_KitchenV13Nutrition',
        '20261118100000_KitchenSourcesMenusEstimates',
        '20261129090000_TeacherAttendance',
        '20261129120000_ServingVersionGraph',
        '20261130192444_ServingGraphIntegrityConstraints',
        '20261202122951_ServingPhotoEvidence',
        '20261203000000_ServingGraphPostPhotoReconciliation',
        '20261203202310_MonthlyReportDraft',
        '20261204054238_MonthlyReportApproval',
        '20261204122942_MonthlyReportRecomputedInspectorScope',
        '20261205152119_MonthlyReportConcurrencyAndTriggerHardening'
    ];
    c_target_migrations CONSTANT text[] := ARRAY[
        '20261218160323_Wf0304ServingAndPreparationLock',
        '20261224122510_KitchenFoodSamples',
        '20261224125340_CookingPreparations'
    ];
    c_required_baseline_tables CONSTANT text[] := ARRAY[
        'PortionAmendmentResolutions',
        'ServedDishes',
        'ServingVersions',
        'Classes',
        'MealDays',
        'MenuVersions',
        'PortionSettlements'
    ];
    v_missing_baseline text[];
    v_unknown_migrations text[];
    v_missing_tables text[] := ARRAY[]::text[];
    v_table text;
    v_has_m1 boolean;
    v_has_m2 boolean;
    v_has_m3 boolean;
BEGIN
    IF to_regclass(format('%I.%I', v_schema, '__EFMigrationsHistory')) IS NULL THEN
        RAISE EXCEPTION 'PRECONDITION FAILED: "__EFMigrationsHistory" does not exist in schema "%". This script can only upgrade databases already at 20261205152119_MonthlyReportConcurrencyAndTriggerHardening.', v_schema;
    END IF;

    SELECT array_agg(req ORDER BY ord ASC)
    INTO v_missing_baseline
    FROM unnest(c_baseline_migrations) WITH ORDINALITY AS b(req, ord)
    WHERE NOT EXISTS (
        SELECT 1
        FROM "__EFMigrationsHistory" h
        WHERE h."MigrationId" = b.req
    );

    IF v_missing_baseline IS NOT NULL THEN
        RAISE EXCEPTION 'PRECONDITION FAILED: Missing baseline migrations (%): %. Databases older than 20261205152119 must NOT run upgrade-from-20261205.sql; follow Section 5 of be/scripts/db-upgrade/README.md to generate a full idempotent script from dotnet ef.',
            array_length(v_missing_baseline, 1),
            array_to_string(v_missing_baseline, ', ');
    END IF;

    SELECT array_agg(h."MigrationId" ORDER BY h."MigrationId" ASC)
    INTO v_unknown_migrations
    FROM "__EFMigrationsHistory" h
    WHERE NOT (h."MigrationId" = ANY (c_baseline_migrations || c_target_migrations));

    IF v_unknown_migrations IS NOT NULL THEN
        RAISE EXCEPTION 'PRECONDITION FAILED: Unrecognized migrations outside expected main branch history: %. Verify branch alignment before upgrading.',
            array_to_string(v_unknown_migrations, ', ');
    END IF;

    v_has_m1 := EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = c_target_migrations[1]);
    v_has_m2 := EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = c_target_migrations[2]);
    v_has_m3 := EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = c_target_migrations[3]);

    IF (v_has_m2 AND NOT v_has_m1) OR (v_has_m3 AND (NOT v_has_m2 OR NOT v_has_m1)) THEN
        RAISE EXCEPTION 'PRECONDITION FAILED: Inconsistent target migration history order (m1=%, m2=%, m3=%). Refusing to run DDL.',
            v_has_m1, v_has_m2, v_has_m3;
    END IF;

    FOREACH v_table IN ARRAY c_required_baseline_tables LOOP
        IF to_regclass(format('%I.%I', v_schema, v_table)) IS NULL THEN
            v_missing_tables := array_append(v_missing_tables, v_table);
        END IF;
    END LOOP;

    IF array_length(v_missing_tables, 1) IS NOT NULL THEN
        RAISE EXCEPTION 'PRECONDITION FAILED: Missing expected 20261205152119 baseline tables in schema "%": %.',
            v_schema,
            array_to_string(v_missing_tables, ', ');
    END IF;
END $GUARD$;

START TRANSACTION;

DO $EF$
DECLARE
    c_prev_mig CONSTANT text := '20261205152119' || '_MonthlyReportConcurrencyAndTriggerHardening';
    c_mig CONSTANT text := '20261218160323_Wf0304ServingAndPreparationLock';
    c_ef_ver CONSTANT text := 8::text || '.' || 0::text || '.' || 11::text;
    c_outcome_approved CONSTANT text := 'APPROVED';
    c_outcome_rejected CONSTANT text := 'REJECTED';
BEGIN
    IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = c_mig) THEN
        IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = c_prev_mig) THEN
            RAISE EXCEPTION 'PRECONDITION FAILED (M1): Required migration % must exist before applying %.', c_prev_mig, c_mig;
        END IF;

        IF to_regclass(quote_ident(current_schema()) || '."ServedDishes"') IS NULL
           OR to_regclass(quote_ident(current_schema()) || '."PortionAmendmentResolutions"') IS NULL THEN
            RAISE EXCEPTION 'PRECONDITION FAILED: Baseline tables missing before applying %.', c_mig;
        END IF;

        ALTER TABLE "ServedDishes" DROP CONSTRAINT "CK_ServedDishes_ServedPortions_Positive";

        ALTER TABLE "ServingVersions" ADD "CookedPortions" integer;

        ALTER TABLE "ServingVersions" ADD "MealServedPortions" integer;

        ALTER TABLE "ServingVersions" ADD "VarianceReason" character varying(500);

        ALTER TABLE "ServedDishes" ADD "DishCookedPortions" integer;

        ALTER TABLE "PortionAmendmentResolutions" ADD "Outcome" character varying(24) NOT NULL DEFAULT 'REJECTED';

        UPDATE "PortionAmendmentResolutions"
        SET "Outcome" = CASE WHEN "Approved" THEN c_outcome_approved ELSE c_outcome_rejected END
        WHERE "Approved" IS NOT NULL;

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

        ALTER TABLE "ServingVersions" ADD CONSTRAINT "CK_ServingVersions_CookedPortions_Positive" CHECK ("CookedPortions" IS NULL OR "CookedPortions" > 0);

        ALTER TABLE "ServingVersions" ADD CONSTRAINT "CK_ServingVersions_MealServedPortions_NonNegative" CHECK ("MealServedPortions" IS NULL OR "MealServedPortions" >= 0);

        ALTER TABLE "ServedDishes" ADD CONSTRAINT "CK_ServedDishes_DishCookedPortions_Positive" CHECK ("DishCookedPortions" IS NULL OR "DishCookedPortions" > 0);

        ALTER TABLE "ServedDishes" ADD CONSTRAINT "CK_ServedDishes_ServedPortions_NonNegative" CHECK ("ServedPortions" >= 0);

        EXECUTE 'ALTER TABLE "PortionAmendmentResolutions" ADD CONSTRAINT "CK_PortionAmendmentResolutions_Approved_Outcome_Consistent" CHECK (("Approved" = TRUE AND "Outcome" = ''APPROVED'') OR ("Approved" = FALSE AND "Outcome" IN (''REJECTED'', ''EXPIRED'')))';

        EXECUTE 'ALTER TABLE "PortionAmendmentResolutions" ADD CONSTRAINT "CK_PortionAmendmentResolutions_Outcome" CHECK ("Outcome" IN (''APPROVED'', ''REJECTED'', ''EXPIRED''))';

        CREATE INDEX "IX_KitchenPreparationLocks_ClassId" ON "KitchenPreparationLocks" ("ClassId");

        CREATE UNIQUE INDEX "IX_KitchenPreparationLocks_MealDayId" ON "KitchenPreparationLocks" ("MealDayId") WHERE "ClassId" IS NULL;

        CREATE UNIQUE INDEX "IX_KitchenPreparationLocks_MealDayId_ClassId" ON "KitchenPreparationLocks" ("MealDayId", "ClassId") WHERE "ClassId" IS NOT NULL;

        CREATE INDEX "IX_KitchenPreparationLocks_SettlementId" ON "KitchenPreparationLocks" ("SettlementId");

        INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
        VALUES (c_mig, c_ef_ver);
    END IF;
END $EF$;

COMMIT;

START TRANSACTION;

DO $EF$
DECLARE
    c_prev_mig CONSTANT text := '20261218160323' || '_Wf0304ServingAndPreparationLock';
    c_mig CONSTANT text := '20261224122510_KitchenFoodSamples';
    c_ef_ver CONSTANT text := 8::text || '.' || 0::text || '.' || 11::text;
BEGIN
    IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = c_mig) THEN
        IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = c_prev_mig) THEN
            RAISE EXCEPTION 'PRECONDITION FAILED (M2): Required migration % must exist before applying %.', c_prev_mig, c_mig;
        END IF;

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

        CREATE INDEX "IX_FoodSamplePhotos_FoodSampleId" ON "FoodSamplePhotos" ("FoodSampleId");

        CREATE UNIQUE INDEX "IX_FoodSamples_Code" ON "FoodSamples" ("Code");

        CREATE INDEX "IX_FoodSamples_ServedDishId" ON "FoodSamples" ("ServedDishId");

        INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
        VALUES (c_mig, c_ef_ver);
    END IF;
END $EF$;

COMMIT;

START TRANSACTION;

DO $EF$
DECLARE
    c_prev_mig CONSTANT text := '20261224122510' || '_KitchenFoodSamples';
    c_mig CONSTANT text := '20261224125340_CookingPreparations';
    c_ef_ver CONSTANT text := 8::text || '.' || 0::text || '.' || 11::text;
BEGIN
    IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = c_mig) THEN
        IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = c_prev_mig) THEN
            RAISE EXCEPTION 'PRECONDITION FAILED (M3): Required migration % must exist before applying %.', c_prev_mig, c_mig;
        END IF;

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

        CREATE INDEX "IX_CookingPreparations_ClassId" ON "CookingPreparations" ("ClassId");

        CREATE UNIQUE INDEX "IX_CookingPreparations_MealDayId_ClassId_Revision" ON "CookingPreparations" ("MealDayId", "ClassId", "Revision");

        CREATE INDEX "IX_CookingPreparations_MenuVersionId" ON "CookingPreparations" ("MenuVersionId");

        CREATE INDEX "IX_CookingPreparations_SettlementId" ON "CookingPreparations" ("SettlementId");

        INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
        VALUES (c_mig, c_ef_ver);
    END IF;
END $EF$;

COMMIT;
