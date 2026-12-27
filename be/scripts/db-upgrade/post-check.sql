-- ============================================================================
-- MealTrace Shared DB Post-Upgrade Read-Only Verification
-- Target: 20261224125340_CookingPreparations
-- Mode:   READ-ONLY (SELECT only; verifies schema, constraints, indexes, triggers)
-- ============================================================================

\echo '=== [1/7] Target Migrations Applied Check ==='
SELECT
    m.migration_id,
    h."ProductVersion",
    (h."MigrationId" IS NOT NULL) AS applied
FROM (VALUES
    ('20261205152119_MonthlyReportConcurrencyAndTriggerHardening'),
    ('20261218160323_Wf0304ServingAndPreparationLock'),
    ('20261224122510_KitchenFoodSamples'),
    ('20261224125340_CookingPreparations')
) AS m(migration_id)
LEFT JOIN "__EFMigrationsHistory" h ON h."MigrationId" = m.migration_id
ORDER BY m.migration_id;

\echo '=== [2/7] PortionAmendmentResolutions Outcome Backfill & Consistency ==='
SELECT
    "Approved",
    "Outcome",
    COUNT(*) AS row_count
FROM "PortionAmendmentResolutions"
GROUP BY "Approved", "Outcome"
ORDER BY "Approved" DESC, "Outcome";

SELECT
    COUNT(*) AS outcome_consistency_violations
FROM "PortionAmendmentResolutions"
WHERE NOT (
    ("Approved" = TRUE AND "Outcome" = 'APPROVED')
    OR ("Approved" = FALSE AND "Outcome" IN ('REJECTED', 'EXPIRED'))
);

\echo '=== [3/7] New Tables & Columns Presence Check ==='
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

\echo '=== [4/7] Foreign Keys Check (9 expected, all convalidated = true) ==='
SELECT
    e.constraint_name,
    rel.relname AS table_name,
    con.convalidated,
    con.confdeltype AS on_delete_action
FROM (VALUES
    ('FK_KitchenPreparationLocks_Classes_ClassId'),
    ('FK_KitchenPreparationLocks_MealDays_MealDayId'),
    ('FK_KitchenPreparationLocks_PortionSettlements_SettlementId'),
    ('FK_FoodSamples_ServedDishes_ServedDishId'),
    ('FK_FoodSamplePhotos_FoodSamples_FoodSampleId'),
    ('FK_CookingPreparations_Classes_ClassId'),
    ('FK_CookingPreparations_MealDays_MealDayId'),
    ('FK_CookingPreparations_MenuVersions_MenuVersionId'),
    ('FK_CookingPreparations_PortionSettlements_SettlementId')
) AS e(constraint_name)
LEFT JOIN pg_constraint con
    ON con.conname = e.constraint_name
   AND con.contype = 'f'
   AND con.connamespace = (SELECT oid FROM pg_namespace WHERE nspname = current_schema())
LEFT JOIN pg_class rel ON rel.oid = con.conrelid
ORDER BY e.constraint_name;

\echo '=== [5/7] CHECK Constraints Check (6 new validated = true, legacy positive CK removed) ==='
SELECT
    e.constraint_name,
    rel.relname AS table_name,
    con.convalidated,
    pg_get_constraintdef(con.oid) AS definition
FROM (VALUES
    ('CK_ServingVersions_CookedPortions_Positive'),
    ('CK_ServingVersions_MealServedPortions_NonNegative'),
    ('CK_ServedDishes_DishCookedPortions_Positive'),
    ('CK_ServedDishes_ServedPortions_NonNegative'),
    ('CK_PortionAmendmentResolutions_Outcome'),
    ('CK_PortionAmendmentResolutions_Approved_Outcome_Consistent')
) AS e(constraint_name)
LEFT JOIN pg_constraint con
    ON con.conname = e.constraint_name
   AND con.contype = 'c'
   AND con.connamespace = (SELECT oid FROM pg_namespace WHERE nspname = current_schema())
LEFT JOIN pg_class rel ON rel.oid = con.conrelid
ORDER BY e.constraint_name;

SELECT
    EXISTS (
        SELECT 1
        FROM pg_constraint con
        JOIN pg_class rel ON rel.oid = con.conrelid
        JOIN pg_namespace nsp ON nsp.oid = rel.relnamespace
        WHERE nsp.nspname = current_schema()
          AND rel.relname = 'ServedDishes'
          AND con.conname = 'CK_ServedDishes_ServedPortions_Positive'
    ) AS legacy_positive_ck_still_present;

\echo '=== [6/7] New Indexes Check (11 expected, all indisvalid = true) ==='
SELECT
    e.index_name,
    tbl.relname AS table_name,
    idx.indisunique,
    idx.indisvalid,
    pg_get_indexdef(idx.indexrelid) AS definition
FROM (VALUES
    ('IX_KitchenPreparationLocks_ClassId'),
    ('IX_KitchenPreparationLocks_MealDayId'),
    ('IX_KitchenPreparationLocks_MealDayId_ClassId'),
    ('IX_KitchenPreparationLocks_SettlementId'),
    ('IX_FoodSamplePhotos_FoodSampleId'),
    ('IX_FoodSamples_Code'),
    ('IX_FoodSamples_ServedDishId'),
    ('IX_CookingPreparations_ClassId'),
    ('IX_CookingPreparations_MealDayId_ClassId_Revision'),
    ('IX_CookingPreparations_MenuVersionId'),
    ('IX_CookingPreparations_SettlementId')
) AS e(index_name)
LEFT JOIN pg_class icls
    ON icls.relname = e.index_name
   AND icls.relkind = 'i'
   AND icls.relnamespace = (SELECT oid FROM pg_namespace WHERE nspname = current_schema())
LEFT JOIN pg_index idx ON idx.indexrelid = icls.oid
LEFT JOIN pg_class tbl ON tbl.oid = idx.indrelid
ORDER BY e.index_name;

\echo '=== [7/7] MonthlyReports* Immutability Triggers & Overall Summary ==='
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

WITH checks AS (
    SELECT
        (SELECT COUNT(*)
         FROM "__EFMigrationsHistory"
         WHERE "MigrationId" IN (
             '20261218160323_Wf0304ServingAndPreparationLock',
             '20261224122510_KitchenFoodSamples',
             '20261224125340_CookingPreparations'
         )) AS applied_target_migrations,
        (SELECT COUNT(*)
         FROM "PortionAmendmentResolutions"
         WHERE NOT (
             ("Approved" = TRUE AND "Outcome" = 'APPROVED')
             OR ("Approved" = FALSE AND "Outcome" IN ('REJECTED', 'EXPIRED'))
         )) AS outcome_violations,
        (SELECT COUNT(*)
         FROM information_schema.tables
         WHERE table_schema = current_schema()
           AND table_name IN (
               'KitchenPreparationLocks',
               'FoodSamples',
               'FoodSamplePhotos',
               'CookingPreparations'
           )) AS new_tables,
        (SELECT COUNT(*)
         FROM pg_constraint con
         WHERE con.connamespace = (SELECT oid FROM pg_namespace WHERE nspname = current_schema())
           AND con.contype = 'f'
           AND con.convalidated = TRUE
           AND con.conname IN (
               'FK_KitchenPreparationLocks_Classes_ClassId',
               'FK_KitchenPreparationLocks_MealDays_MealDayId',
               'FK_KitchenPreparationLocks_PortionSettlements_SettlementId',
               'FK_FoodSamples_ServedDishes_ServedDishId',
               'FK_FoodSamplePhotos_FoodSamples_FoodSampleId',
               'FK_CookingPreparations_Classes_ClassId',
               'FK_CookingPreparations_MealDays_MealDayId',
               'FK_CookingPreparations_MenuVersions_MenuVersionId',
               'FK_CookingPreparations_PortionSettlements_SettlementId'
           )) AS validated_fks,
        (SELECT COUNT(*)
         FROM pg_constraint con
         WHERE con.connamespace = (SELECT oid FROM pg_namespace WHERE nspname = current_schema())
           AND con.contype = 'c'
           AND con.convalidated = TRUE
           AND con.conname IN (
               'CK_ServingVersions_CookedPortions_Positive',
               'CK_ServingVersions_MealServedPortions_NonNegative',
               'CK_ServedDishes_DishCookedPortions_Positive',
               'CK_ServedDishes_ServedPortions_NonNegative',
               'CK_PortionAmendmentResolutions_Outcome',
               'CK_PortionAmendmentResolutions_Approved_Outcome_Consistent'
           )) AS validated_cks,
        (SELECT COUNT(*)
         FROM pg_constraint con
         JOIN pg_class rel ON rel.oid = con.conrelid
         JOIN pg_namespace nsp ON nsp.oid = rel.relnamespace
         WHERE nsp.nspname = current_schema()
           AND rel.relname = 'ServedDishes'
           AND con.conname = 'CK_ServedDishes_ServedPortions_Positive') AS legacy_positive_ck_count,
        (SELECT COUNT(*)
         FROM pg_class icls
         JOIN pg_index idx ON idx.indexrelid = icls.oid
         WHERE icls.relnamespace = (SELECT oid FROM pg_namespace WHERE nspname = current_schema())
           AND icls.relkind = 'i'
           AND idx.indisvalid = TRUE
           AND icls.relname IN (
               'IX_KitchenPreparationLocks_ClassId',
               'IX_KitchenPreparationLocks_MealDayId',
               'IX_KitchenPreparationLocks_MealDayId_ClassId',
               'IX_KitchenPreparationLocks_SettlementId',
               'IX_FoodSamplePhotos_FoodSampleId',
               'IX_FoodSamples_Code',
               'IX_FoodSamples_ServedDishId',
               'IX_CookingPreparations_ClassId',
               'IX_CookingPreparations_MealDayId_ClassId_Revision',
               'IX_CookingPreparations_MenuVersionId',
               'IX_CookingPreparations_SettlementId'
           )) AS valid_indexes,
        (SELECT COUNT(*)
         FROM pg_trigger trg
         JOIN pg_class cls ON cls.oid = trg.tgrelid
         JOIN pg_namespace nsp ON nsp.oid = cls.relnamespace
         WHERE nsp.nspname = current_schema()
           AND NOT trg.tgisinternal
           AND trg.tgenabled = 'O'
           AND cls.relname LIKE 'MonthlyReport%'
           AND trg.tgname IN (
               'monthly_report_state_immutable',
               'monthly_report_approval_immutable',
               'monthly_report_recomputation_immutable',
               'monthly_report_draft_versions_immutable',
               'monthly_report_draft_events_immutable'
           )) AS intact_monthly_report_triggers
)
SELECT
    *,
    CASE
        WHEN applied_target_migrations = 3
         AND outcome_violations = 0
         AND new_tables = 4
         AND validated_fks = 9
         AND validated_cks = 6
         AND legacy_positive_ck_count = 0
         AND valid_indexes = 11
         AND intact_monthly_report_triggers = 5
        THEN 'PASS'
        ELSE 'FAIL'
    END AS overall_status
FROM checks;
