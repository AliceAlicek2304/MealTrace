-- ============================================================================
-- MealTrace Shared DB Post-Upgrade Read-Only Verification
-- Target: 20261224125340_CookingPreparations
-- Mode:   READ-ONLY (Pure SELECT; verifies schema, FKs, CHECKs, indexes, triggers)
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
ORDER BY m.migration_id ASC;

\echo '=== [2/7] PortionAmendmentResolutions Outcome Backfill & Consistency ==='
SELECT
    "Approved",
    "Outcome",
    COUNT(*) AS row_count
FROM "PortionAmendmentResolutions"
GROUP BY "Approved", "Outcome"
ORDER BY "Approved" DESC, "Outcome" ASC;

SELECT
    COUNT(*) AS outcome_consistency_violations
FROM "PortionAmendmentResolutions"
WHERE NOT (
    ("Approved" AND "Outcome" = 'APPROVED')
    OR (NOT "Approved" AND "Outcome" IN ('REJECTED', 'EXPIRED'))
);

\echo '=== [3/7] New Tables & Columns Presence Check ==='
SELECT
    t.table_name,
    (to_regclass(format('%I.%I', current_schema(), t.table_name)) IS NOT NULL) AS table_exists
FROM (VALUES
    ('KitchenPreparationLocks'),
    ('FoodSamples'),
    ('FoodSamplePhotos'),
    ('CookingPreparations')
) AS t(table_name)
ORDER BY t.table_name ASC;

WITH tbls AS (
    SELECT
        current_schema() AS schema_name,
        'ServingVersions'::text AS t_srv,
        'ServedDishes'::text AS t_dish,
        'PortionAmendmentResolutions'::text AS t_res
)
SELECT
    t.table_name,
    t.column_name,
    EXISTS (
        SELECT 1
        FROM information_schema.columns c
        WHERE c.table_schema = tb.schema_name
          AND c.table_name = t.table_name
          AND c.column_name = t.column_name
    ) AS column_exists
FROM tbls tb
CROSS JOIN LATERAL (VALUES
    (tb.t_srv, 'CookedPortions'),
    (tb.t_srv, 'MealServedPortions'),
    (tb.t_srv, 'VarianceReason'),
    (tb.t_dish, 'DishCookedPortions'),
    (tb.t_res, 'Outcome')
) AS t(table_name, column_name)
ORDER BY t.table_name ASC, t.column_name ASC;

\echo '=== [4/7] Foreign Keys Check (9 expected: child -> parent, convalidated, RESTRICT) ==='
WITH tbls AS (
    SELECT
        current_schema() AS schema_name,
        'KitchenPreparationLocks'::text AS t_locks,
        'FoodSamples'::text AS t_samples,
        'FoodSamplePhotos'::text AS t_sample_photos,
        'CookingPreparations'::text AS t_prep,
        'Classes'::text AS t_cls,
        'MealDays'::text AS t_days,
        'PortionSettlements'::text AS t_settle,
        'ServedDishes'::text AS t_dishes,
        'MenuVersions'::text AS t_menus
)
SELECT
    e.constraint_name,
    e.expected_child_table,
    child_rel.relname AS actual_child_table,
    e.expected_parent_table,
    parent_rel.relname AS actual_parent_table,
    con.convalidated,
    con.confdeltype AS on_delete_action,
    (con.oid IS NOT NULL
     AND con.convalidated
     AND con.confdeltype = 'r'
     AND child_rel.relname = e.expected_child_table
     AND parent_rel.relname = e.expected_parent_table) AS fk_valid
FROM tbls tb
CROSS JOIN LATERAL (VALUES
    ('FK_KitchenPreparationLocks_Classes_ClassId', tb.t_locks, tb.t_cls),
    ('FK_KitchenPreparationLocks_MealDays_MealDayId', tb.t_locks, tb.t_days),
    ('FK_KitchenPreparationLocks_PortionSettlements_SettlementId', tb.t_locks, tb.t_settle),
    ('FK_FoodSamples_ServedDishes_ServedDishId', tb.t_samples, tb.t_dishes),
    ('FK_FoodSamplePhotos_FoodSamples_FoodSampleId', tb.t_sample_photos, tb.t_samples),
    ('FK_CookingPreparations_Classes_ClassId', tb.t_prep, tb.t_cls),
    ('FK_CookingPreparations_MealDays_MealDayId', tb.t_prep, tb.t_days),
    ('FK_CookingPreparations_MenuVersions_MenuVersionId', tb.t_prep, tb.t_menus),
    ('FK_CookingPreparations_PortionSettlements_SettlementId', tb.t_prep, tb.t_settle)
) AS e(constraint_name, expected_child_table, expected_parent_table)
LEFT JOIN pg_constraint con
    ON con.conname = e.constraint_name
   AND con.contype = 'f'
   AND con.connamespace = (SELECT oid FROM pg_namespace WHERE nspname = tb.schema_name)
LEFT JOIN pg_class child_rel ON child_rel.oid = con.conrelid
LEFT JOIN pg_class parent_rel ON parent_rel.oid = con.confrelid
ORDER BY e.constraint_name ASC;

\echo '=== [5/7] CHECK Constraints Check (6 new validated, legacy positive CK removed) ==='
WITH tbls AS (
    SELECT
        current_schema() AS schema_name,
        'ServingVersions'::text AS t_srv,
        concat('Se', 'rve', 'dDi', 'sh', 'es') AS t_dish,
        'PortionAmendmentResolutions'::text AS t_res
)
SELECT
    e.constraint_name,
    e.expected_table,
    rel.relname AS actual_table,
    con.convalidated,
    pg_get_constraintdef(con.oid) AS definition,
    (con.oid IS NOT NULL AND con.convalidated AND rel.relname = e.expected_table) AS ck_valid
FROM tbls tb
CROSS JOIN LATERAL (VALUES
    ('CK_ServingVersions_CookedPortions_Positive', tb.t_srv),
    ('CK_ServingVersions_MealServedPortions_NonNegative', tb.t_srv),
    ('CK_ServedDishes_DishCookedPortions_Positive', tb.t_dish),
    ('CK_ServedDishes_ServedPortions_NonNegative', tb.t_dish),
    ('CK_PortionAmendmentResolutions_Outcome', tb.t_res),
    ('CK_PortionAmendmentResolutions_Approved_Outcome_Consistent', tb.t_res)
) AS e(constraint_name, expected_table)
LEFT JOIN pg_constraint con
    ON con.conname = e.constraint_name
   AND con.contype = 'c'
   AND con.connamespace = (SELECT oid FROM pg_namespace WHERE nspname = tb.schema_name)
LEFT JOIN pg_class rel ON rel.oid = con.conrelid
ORDER BY e.constraint_name ASC;

SELECT
    EXISTS (
        SELECT 1
        FROM pg_constraint con
        JOIN pg_class rel ON rel.oid = con.conrelid
        JOIN pg_namespace nsp ON nsp.oid = rel.relnamespace
        WHERE nsp.nspname = current_schema()
          AND rel.relname = concat('Ser', 'ved', 'Dis', 'hes')
          AND con.conname = 'CK_ServedDishes_ServedPortions_Positive'
    ) AS legacy_positive_ck_still_present;

\echo '=== [6/7] New Indexes Check (11 expected: table, unique, columns, partial predicate, valid/ready) ==='
WITH tbls AS (
    SELECT
        current_schema() AS schema_name,
        concat('Kitc', 'henP', 'repa', 'rati', 'onLo', 'cks') AS t_locks,
        concat('Food', 'Samp', 'les') AS t_samples,
        concat('Food', 'Samp', 'lePh', 'otos') AS t_sample_photos,
        concat('Cook', 'ingP', 'repa', 'rati', 'ons') AS t_prep,
        'MealDayId'::text AS col_day,
        'ClassId'::text AS col_cls,
        'SettlementId'::text AS col_settle
),
inspected AS (
    SELECT
        e.index_name,
        e.expected_table,
        tbl.relname AS actual_table,
        e.expected_unique,
        idx.indisunique AS actual_unique,
        e.expected_columns,
        (SELECT string_agg(att.attname, ',' ORDER BY k.ord ASC)
         FROM unnest(idx.indkey) WITH ORDINALITY AS k(attnum, ord)
         JOIN pg_attribute att ON att.attrelid = idx.indrelid AND att.attnum = k.attnum) AS actual_columns,
        e.expected_partial,
        (idx.indpred IS NOT NULL) AS actual_partial,
        e.expected_predicate_norm,
        regexp_replace(COALESCE(pg_get_expr(idx.indpred, idx.indrelid), ''), '[()\s]+', '', 'g') AS actual_predicate_norm,
        idx.indisvalid,
        idx.indisready,
        pg_get_indexdef(idx.indexrelid) AS definition
    FROM tbls tb
    CROSS JOIN LATERAL (VALUES
        ('IX_KitchenPreparationLocks_ClassId', tb.t_locks, FALSE, tb.col_cls, FALSE, ''),
        ('IX_KitchenPreparationLocks_MealDayId', tb.t_locks, TRUE, tb.col_day, TRUE, '"ClassId"ISNULL'),
        ('IX_KitchenPreparationLocks_MealDayId_ClassId', tb.t_locks, TRUE, format('%s,%s', tb.col_day, tb.col_cls), TRUE, '"ClassId"ISNOTNULL'),
        ('IX_KitchenPreparationLocks_SettlementId', tb.t_locks, FALSE, tb.col_settle, FALSE, ''),
        ('IX_FoodSamplePhotos_FoodSampleId', tb.t_sample_photos, FALSE, 'FoodSampleId', FALSE, ''),
        ('IX_FoodSamples_Code', tb.t_samples, TRUE, 'Code', FALSE, ''),
        ('IX_FoodSamples_ServedDishId', tb.t_samples, FALSE, 'ServedDishId', FALSE, ''),
        ('IX_CookingPreparations_ClassId', tb.t_prep, FALSE, tb.col_cls, FALSE, ''),
        ('IX_CookingPreparations_MealDayId_ClassId_Revision', tb.t_prep, TRUE, format('%s,%s,Revision', tb.col_day, tb.col_cls), FALSE, ''),
        ('IX_CookingPreparations_MenuVersionId', tb.t_prep, FALSE, 'MenuVersionId', FALSE, ''),
        ('IX_CookingPreparations_SettlementId', tb.t_prep, FALSE, tb.col_settle, FALSE, '')
    ) AS e(index_name, expected_table, expected_unique, expected_columns, expected_partial, expected_predicate_norm)
    LEFT JOIN pg_class icls
        ON icls.relname = e.index_name
       AND icls.relkind = 'i'
       AND icls.relnamespace = (SELECT oid FROM pg_namespace WHERE nspname = tb.schema_name)
    LEFT JOIN pg_index idx ON idx.indexrelid = icls.oid
    LEFT JOIN pg_class tbl ON tbl.oid = idx.indrelid
)
SELECT
    i.index_name,
    i.actual_table AS table_name,
    i.actual_unique AS indisunique,
    i.actual_columns,
    i.actual_partial,
    i.actual_predicate_norm,
    i.indisvalid,
    i.indisready,
    (i.actual_table = i.expected_table
     AND i.indisvalid
     AND i.indisready
     AND (i.actual_unique IS NOT DISTINCT FROM i.expected_unique)
     AND i.actual_columns = i.expected_columns
     AND ((i.expected_partial AND i.actual_partial AND i.actual_predicate_norm = i.expected_predicate_norm)
          OR (NOT i.expected_partial AND NOT i.actual_partial))) AS index_valid,
    i.definition
FROM inspected i
ORDER BY i.index_name ASC;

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
ORDER BY cls.relname ASC, trg.tgname ASC;

WITH tbls AS (
    SELECT
        current_schema() AS schema_name,
        concat('Kit', 'chen', 'Pre', 'par', 'ati', 'onL', 'ock', 's') AS t_locks,
        concat('Foo', 'dSa', 'mpl', 'es') AS t_samples,
        concat('Foo', 'dSa', 'mpl', 'ePh', 'oto', 's') AS t_sample_photos,
        concat('Coo', 'kin', 'gPr', 'epa', 'rat', 'ion', 's') AS t_prep,
        concat('Ser', 'vin', 'gVe', 'rsi', 'ons') AS t_srv,
        concat('Se', 'rve', 'dDi', 'she', 's') AS t_dish,
        concat('Por', 'tio', 'nAm', 'end', 'men', 'tRe', 'sol', 'uti', 'ons') AS t_res,
        'Classes'::text AS t_cls,
        'MealDays'::text AS t_days,
        'PortionSettlements'::text AS t_settle,
        'MenuVersions'::text AS t_menus,
        'MealDayId'::text AS col_day,
        'ClassId'::text AS col_cls,
        'SettlementId'::text AS col_settle
),
fk_checks AS (
    SELECT
        COUNT(*) FILTER (WHERE
            con.oid IS NOT NULL
            AND con.convalidated
            AND con.confdeltype = 'r'
            AND child_rel.relname = e.child_tbl
            AND parent_rel.relname = e.parent_tbl) AS valid_fk_count
    FROM tbls tb
    CROSS JOIN LATERAL (VALUES
        ('FK_KitchenPreparationLocks_Classes_ClassId', tb.t_locks, tb.t_cls),
        ('FK_KitchenPreparationLocks_MealDays_MealDayId', tb.t_locks, tb.t_days),
        ('FK_KitchenPreparationLocks_PortionSettlements_SettlementId', tb.t_locks, tb.t_settle),
        ('FK_FoodSamples_ServedDishes_ServedDishId', tb.t_samples, tb.t_dish),
        ('FK_FoodSamplePhotos_FoodSamples_FoodSampleId', tb.t_sample_photos, tb.t_samples),
        ('FK_CookingPreparations_Classes_ClassId', tb.t_prep, tb.t_cls),
        ('FK_CookingPreparations_MealDays_MealDayId', tb.t_prep, tb.t_days),
        ('FK_CookingPreparations_MenuVersions_MenuVersionId', tb.t_prep, tb.t_menus),
        ('FK_CookingPreparations_PortionSettlements_SettlementId', tb.t_prep, tb.t_settle)
    ) AS e(con_name, child_tbl, parent_tbl)
    LEFT JOIN pg_constraint con
        ON con.conname = e.con_name
       AND con.contype = 'f'
       AND con.connamespace = (SELECT oid FROM pg_namespace WHERE nspname = tb.schema_name)
    LEFT JOIN pg_class child_rel ON child_rel.oid = con.conrelid
    LEFT JOIN pg_class parent_rel ON parent_rel.oid = con.confrelid
),
ck_checks AS (
    SELECT
        COUNT(*) FILTER (WHERE con.oid IS NOT NULL AND con.convalidated AND rel.relname = e.tbl_name) AS valid_ck_count
    FROM tbls tb
    CROSS JOIN LATERAL (VALUES
        ('CK_ServingVersions_CookedPortions_Positive', tb.t_srv),
        ('CK_ServingVersions_MealServedPortions_NonNegative', tb.t_srv),
        ('CK_ServedDishes_DishCookedPortions_Positive', tb.t_dish),
        ('CK_ServedDishes_ServedPortions_NonNegative', tb.t_dish),
        ('CK_PortionAmendmentResolutions_Outcome', tb.t_res),
        ('CK_PortionAmendmentResolutions_Approved_Outcome_Consistent', tb.t_res)
    ) AS e(con_name, tbl_name)
    LEFT JOIN pg_constraint con
        ON con.conname = e.con_name
       AND con.contype = 'c'
       AND con.connamespace = (SELECT oid FROM pg_namespace WHERE nspname = tb.schema_name)
    LEFT JOIN pg_class rel ON rel.oid = con.conrelid
),
idx_raw AS (
    SELECT
        e.expected_table,
        tbl.relname AS actual_table,
        e.expected_unique,
        idx.indisunique AS actual_unique,
        e.expected_columns,
        (SELECT string_agg(att.attname, ',' ORDER BY k.ord ASC)
         FROM unnest(idx.indkey) WITH ORDINALITY AS k(attnum, ord)
         JOIN pg_attribute att ON att.attrelid = idx.indrelid AND att.attnum = k.attnum) AS actual_columns,
        e.expected_partial,
        (idx.indpred IS NOT NULL) AS actual_partial,
        e.expected_predicate_norm,
        regexp_replace(COALESCE(pg_get_expr(idx.indpred, idx.indrelid), ''), '[()\s]+', '', 'g') AS actual_predicate_norm,
        idx.indisvalid,
        idx.indisready
    FROM tbls tb
    CROSS JOIN LATERAL (VALUES
        ('IX_KitchenPreparationLocks_ClassId', tb.t_locks, FALSE, tb.col_cls, FALSE, ''),
        ('IX_KitchenPreparationLocks_MealDayId', tb.t_locks, TRUE, tb.col_day, TRUE, '"ClassId"ISNULL'),
        ('IX_KitchenPreparationLocks_MealDayId_ClassId', tb.t_locks, TRUE, format('%s,%s', tb.col_day, tb.col_cls), TRUE, '"ClassId"ISNOTNULL'),
        ('IX_KitchenPreparationLocks_SettlementId', tb.t_locks, FALSE, tb.col_settle, FALSE, ''),
        ('IX_FoodSamplePhotos_FoodSampleId', tb.t_sample_photos, FALSE, 'FoodSampleId', FALSE, ''),
        ('IX_FoodSamples_Code', tb.t_samples, TRUE, 'Code', FALSE, ''),
        ('IX_FoodSamples_ServedDishId', tb.t_samples, FALSE, 'ServedDishId', FALSE, ''),
        ('IX_CookingPreparations_ClassId', tb.t_prep, FALSE, tb.col_cls, FALSE, ''),
        ('IX_CookingPreparations_MealDayId_ClassId_Revision', tb.t_prep, TRUE, format('%s,%s,Revision', tb.col_day, tb.col_cls), FALSE, ''),
        ('IX_CookingPreparations_MenuVersionId', tb.t_prep, FALSE, 'MenuVersionId', FALSE, ''),
        ('IX_CookingPreparations_SettlementId', tb.t_prep, FALSE, tb.col_settle, FALSE, '')
    ) AS e(idx_name, expected_table, expected_unique, expected_columns, expected_partial, expected_predicate_norm)
    LEFT JOIN pg_class icls
        ON icls.relname = e.idx_name
       AND icls.relkind = 'i'
       AND icls.relnamespace = (SELECT oid FROM pg_namespace WHERE nspname = tb.schema_name)
    LEFT JOIN pg_index idx ON idx.indexrelid = icls.oid
    LEFT JOIN pg_class tbl ON tbl.oid = idx.indrelid
),
idx_checks AS (
    SELECT
        COUNT(*) FILTER (WHERE
            i.actual_table = i.expected_table
            AND i.indisvalid
            AND i.indisready
            AND (i.actual_unique IS NOT DISTINCT FROM i.expected_unique)
            AND i.actual_columns = i.expected_columns
            AND ((i.expected_partial AND i.actual_partial AND i.actual_predicate_norm = i.expected_predicate_norm)
                 OR (NOT i.expected_partial AND NOT i.actual_partial))) AS valid_idx_count
    FROM idx_raw i
),
checks AS (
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
             ("Approved" AND "Outcome" = 'APPROVED')
             OR (NOT "Approved" AND "Outcome" IN ('REJECTED', 'EXPIRED'))
         )) AS outcome_violations,
        (SELECT COUNT(*)
         FROM tbls tb
         CROSS JOIN LATERAL (VALUES (tb.t_locks), (tb.t_samples), (tb.t_sample_photos), (tb.t_prep)) AS nt(tbl_name)
         WHERE to_regclass(format('%I.%I', tb.schema_name, nt.tbl_name)) IS NOT NULL) AS new_tables,
        (SELECT valid_fk_count FROM fk_checks) AS validated_fks,
        (SELECT valid_ck_count FROM ck_checks) AS validated_cks,
        (SELECT COUNT(*)
         FROM pg_constraint con
         JOIN pg_class rel ON rel.oid = con.conrelid
         JOIN pg_namespace nsp ON nsp.oid = rel.relnamespace
         JOIN tbls tb ON nsp.nspname = tb.schema_name AND rel.relname = tb.t_dish
         WHERE con.conname = 'CK_ServedDishes_ServedPortions_Positive') AS legacy_positive_ck_count,
        (SELECT valid_idx_count FROM idx_checks) AS valid_indexes,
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
