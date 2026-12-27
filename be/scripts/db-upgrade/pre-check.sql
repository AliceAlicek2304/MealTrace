-- ============================================================================
-- MealTrace Shared DB Pre-Upgrade Read-Only Verification
-- Baseline expected: 20261205152119_MonthlyReportConcurrencyAndTriggerHardening
-- Target:            20261224125340_CookingPreparations
-- Mode:              READ-ONLY (SELECT only; does not modify schema or data)
-- ============================================================================

\echo '=== [1/6] Applied __EFMigrationsHistory & Baseline Check ==='
SELECT
    "MigrationId",
    "ProductVersion"
FROM "__EFMigrationsHistory"
ORDER BY "MigrationId";

SELECT
    (SELECT "MigrationId"
     FROM "__EFMigrationsHistory"
     ORDER BY "MigrationId" DESC
     LIMIT 1) AS latest_migration,
    EXISTS (
        SELECT 1
        FROM "__EFMigrationsHistory"
        WHERE "MigrationId" = '20261205152119_MonthlyReportConcurrencyAndTriggerHardening'
    ) AS has_20261205_baseline,
    EXISTS (
        SELECT 1
        FROM "__EFMigrationsHistory"
        WHERE "MigrationId" = '20261218160323_Wf0304ServingAndPreparationLock'
    ) AS already_has_20261218_wf0304,
    EXISTS (
        SELECT 1
        FROM "__EFMigrationsHistory"
        WHERE "MigrationId" = '20261224122510_KitchenFoodSamples'
    ) AS already_has_20261224_food_samples,
    EXISTS (
        SELECT 1
        FROM "__EFMigrationsHistory"
        WHERE "MigrationId" = '20261224125340_CookingPreparations'
    ) AS already_has_20261224_cooking_prep;

\echo '=== [2/6] PortionAmendmentResolutions Counts & Orphan Outcome Column Check ==='
SELECT
    COUNT(*) AS total_resolutions,
    COUNT(*) FILTER (WHERE "Approved" = TRUE) AS approved_true_count,
    COUNT(*) FILTER (WHERE "Approved" = FALSE) AS approved_false_count,
    EXISTS (
        SELECT 1
        FROM information_schema.columns
        WHERE table_schema = current_schema()
          AND table_name = 'PortionAmendmentResolutions'
          AND column_name = 'Outcome'
    ) AS outcome_column_already_exists
FROM "PortionAmendmentResolutions";

\echo '=== [3/6] ServedDishes & ServingVersions Pre-Check ==='
SELECT
    COUNT(*) AS total_served_dishes,
    COUNT(*) FILTER (WHERE "ServedPortions" <= 0) AS non_positive_served_portions,
    COUNT(*) FILTER (WHERE "ServedPortions" < 0) AS negative_served_portions,
    EXISTS (
        SELECT 1
        FROM pg_constraint con
        JOIN pg_class rel ON rel.oid = con.conrelid
        JOIN pg_namespace nsp ON nsp.oid = rel.relnamespace
        WHERE nsp.nspname = current_schema()
          AND rel.relname = 'ServedDishes'
          AND con.conname = 'CK_ServedDishes_ServedPortions_Positive'
    ) AS has_legacy_positive_ck
FROM "ServedDishes";

SELECT
    COUNT(*) AS total_serving_versions,
    COUNT(*) FILTER (WHERE "PriorVersionId" IS NOT NULL) AS corrected_serving_versions
FROM "ServingVersions";

\echo '=== [4/6] Target Columns Presence Check (Should be FALSE before upgrade) ==='
SELECT
    t.table_name,
    t.column_name,
    EXISTS (
        SELECT 1
        FROM information_schema.columns c
        WHERE c.table_schema = current_schema()
          AND c.table_name = t.table_name
          AND c.column_name = t.column_name
    ) AS column_exists
FROM (VALUES
    ('ServingVersions', 'CookedPortions'),
    ('ServingVersions', 'MealServedPortions'),
    ('ServingVersions', 'VarianceReason'),
    ('ServedDishes', 'DishCookedPortions'),
    ('PortionAmendmentResolutions', 'Outcome')
) AS t(table_name, column_name)
ORDER BY t.table_name, t.column_name;

\echo '=== [5/6] Target New Tables Presence Check (Should be FALSE before upgrade) ==='
SELECT
    t.table_name,
    EXISTS (
        SELECT 1
        FROM information_schema.tables tbl
        WHERE tbl.table_schema = current_schema()
          AND tbl.table_name = t.table_name
    ) AS table_exists
FROM (VALUES
    ('KitchenPreparationLocks'),
    ('FoodSamples'),
    ('FoodSamplePhotos'),
    ('CookingPreparations')
) AS t(table_name)
ORDER BY t.table_name;

\echo '=== [6/6] MonthlyReports* Immutability Triggers Check (Expected: 5 enabled) ==='
SELECT
    cls.relname AS table_name,
    trg.tgname AS trigger_name,
    trg.tgenabled AS trigger_enabled
FROM pg_trigger trg
JOIN pg_class cls ON cls.oid = trg.tgrelid
JOIN pg_namespace nsp ON nsp.oid = cls.relnamespace
WHERE nsp.nspname = current_schema()
  AND NOT trg.tgisinternal
  AND cls.relname LIKE 'MonthlyReport%'
ORDER BY cls.relname, trg.tgname;

SELECT
    COUNT(*) AS monthly_report_trigger_count
FROM pg_trigger trg
JOIN pg_class cls ON cls.oid = trg.tgrelid
JOIN pg_namespace nsp ON nsp.oid = cls.relnamespace
WHERE nsp.nspname = current_schema()
  AND NOT trg.tgisinternal
  AND cls.relname LIKE 'MonthlyReport%';
