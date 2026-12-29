-- ============================================================================
-- MealTrace Shared DB Post-Upgrade Read-Only Verification
-- Target: 20261224125340_CookingPreparations
-- Mode:   READ-ONLY (Pure SELECT; verifies schema, columns, FKs, CHECKs, indexes, triggers)
-- ============================================================================

\echo '=== [1/4] Target Migrations Applied Check ==='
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

\echo '=== [2/4] PortionAmendmentResolutions Outcome Distribution ==='
SELECT
    "Approved",
    "Outcome",
    COUNT(*) AS row_count
FROM "PortionAmendmentResolutions"
GROUP BY "Approved", "Outcome"
ORDER BY "Approved" DESC, "Outcome" ASC;

\echo '=== [3/4] Live Catalog Snapshot (Constraints, Indexes, MonthlyReport Triggers) ==='
WITH target_tables(table_name, is_new_table) AS (
    VALUES
        ('KitchenPreparationLocks', TRUE),
        ('FoodSamples', TRUE),
        ('FoodSamplePhotos', TRUE),
        ('CookingPreparations', TRUE),
        ('ServingVersions', FALSE),
        ('ServedDishes', FALSE),
        ('PortionAmendmentResolutions', FALSE)
),
live_objects AS (
    SELECT
        CASE WHEN con.contype = 'f' THEN 'FK' ELSE 'CHECK' END AS object_kind,
        cls.relname AS table_name,
        con.conname AS object_name,
        con.convalidated AS is_valid,
        format(
            'cols=[%s]%s def=%s',
            (SELECT string_agg(att.attname, ',' ORDER BY u.ord ASC)
             FROM unnest(con.conkey) WITH ORDINALITY AS u(attnum, ord)
             JOIN pg_attribute att ON att.attrelid = con.conrelid AND att.attnum = u.attnum),
            CASE
                WHEN con.contype = 'f' THEN format(
                    ' -> %s(%s) del=%s',
                    parent_cls.relname,
                    (SELECT string_agg(att.attname, ',' ORDER BY u.ord ASC)
                     FROM unnest(con.confkey) WITH ORDINALITY AS u(attnum, ord)
                     JOIN pg_attribute att ON att.attrelid = con.confrelid AND att.attnum = u.attnum),
                    con.confdeltype
                )
                ELSE ''
            END,
            pg_get_constraintdef(con.oid)
        ) AS details
    FROM pg_constraint con
    JOIN pg_class cls ON cls.oid = con.conrelid
    JOIN pg_namespace nsp ON nsp.oid = con.connamespace
    JOIN target_tables tt ON tt.table_name = cls.relname
    LEFT JOIN pg_class parent_cls ON parent_cls.oid = con.confrelid
    WHERE nsp.nspname = current_schema()
      AND con.contype IN ('f', 'c')
    UNION ALL
    SELECT
        'INDEX' AS object_kind,
        tbl.relname AS table_name,
        icls.relname AS object_name,
        (idx.indisvalid AND idx.indisready) AS is_valid,
        format(
            'unique=%s cols=[%s] partial=%s predicate=%s',
            idx.indisunique,
            (SELECT string_agg(att.attname, ',' ORDER BY k.ord ASC)
             FROM unnest(idx.indkey) WITH ORDINALITY AS k(attnum, ord)
             JOIN pg_attribute att ON att.attrelid = idx.indrelid AND att.attnum = k.attnum),
            (idx.indpred IS NOT NULL),
            COALESCE(pg_get_expr(idx.indpred, idx.indrelid), 'NONE')
        ) AS details
    FROM pg_index idx
    JOIN pg_class icls ON icls.oid = idx.indexrelid
    JOIN pg_class tbl ON tbl.oid = idx.indrelid
    JOIN pg_namespace nsp ON nsp.oid = tbl.relnamespace
    JOIN target_tables tt ON tt.table_name = tbl.relname AND tt.is_new_table
    WHERE nsp.nspname = current_schema()
      AND icls.relkind = 'i'
      AND NOT idx.indisprimary
    UNION ALL
    SELECT
        'TRIGGER' AS object_kind,
        cls.relname AS table_name,
        trg.tgname AS object_name,
        (trg.tgenabled = 'O') AS is_valid,
        format('tgenabled=%s', trg.tgenabled) AS details
    FROM pg_trigger trg
    JOIN pg_class cls ON cls.oid = trg.tgrelid
    JOIN pg_namespace nsp ON nsp.oid = cls.relnamespace
    WHERE nsp.nspname = current_schema()
      AND NOT trg.tgisinternal
      AND cls.relname LIKE 'MonthlyReport%'
)
SELECT
    object_kind,
    table_name,
    object_name,
    is_valid,
    details
FROM live_objects
ORDER BY object_kind ASC, table_name ASC, object_name ASC;

\echo '=== [4/4] Strict Overall Verification Summary ==='
WITH tbls AS (
    SELECT
        current_schema() AS schema_name,
        'KitchenPreparationLocks'::text AS t_locks,
        'FoodSamples'::text AS t_samples,
        'FoodSamplePhotos'::text AS t_sample_photos,
        'CookingPreparations'::text AS t_prep,
        'ServingVersions'::text AS t_srv,
        'ServedDishes'::text AS t_dish,
        'PortionAmendmentResolutions'::text AS t_res,
        'Classes'::text AS t_cls,
        'MealDays'::text AS t_days,
        'PortionSettlements'::text AS t_settle,
        'MenuVersions'::text AS t_menus,
        'Id'::text AS col_id,
        'MealDayId'::text AS col_day,
        'ClassId'::text AS col_cls,
        'SettlementId'::text AS col_settle,
        'ServedDishId'::text AS col_served_dish,
        'FoodSampleId'::text AS col_sample,
        'MenuVersionId'::text AS col_menu_ver
),
col_checks AS (
    SELECT
        COUNT(*) FILTER (WHERE EXISTS (
            SELECT 1
            FROM information_schema.columns col
            WHERE col.table_schema = tb.schema_name
              AND col.table_name = e.tbl_name
              AND col.column_name = e.col_name
        )) AS valid_col_count
    FROM tbls tb
    CROSS JOIN LATERAL (VALUES
        (tb.t_srv, 'CookedPortions'),
        (tb.t_srv, 'MealServedPortions'),
        (tb.t_srv, 'VarianceReason'),
        (tb.t_dish, 'DishCookedPortions'),
        (tb.t_res, 'Outcome')
    ) AS e(tbl_name, col_name)
),
fk_raw AS (
    SELECT
        e.con_name,
        e.child_tbl,
        child_rel.relname AS actual_child_tbl,
        e.expected_child_cols,
        (SELECT string_agg(att.attname, ',' ORDER BY u.ord ASC)
         FROM unnest(con.conkey) WITH ORDINALITY AS u(attnum, ord)
         JOIN pg_attribute att ON att.attrelid = con.conrelid AND att.attnum = u.attnum) AS actual_child_cols,
        e.parent_tbl,
        parent_rel.relname AS actual_parent_tbl,
        e.expected_parent_cols,
        (SELECT string_agg(att.attname, ',' ORDER BY u.ord ASC)
         FROM unnest(con.confkey) WITH ORDINALITY AS u(attnum, ord)
         JOIN pg_attribute att ON att.attrelid = con.confrelid AND att.attnum = u.attnum) AS actual_parent_cols,
        con.convalidated,
        con.confdeltype
    FROM tbls tb
    CROSS JOIN LATERAL (VALUES
        ('FK_KitchenPreparationLocks_Classes_ClassId', tb.t_locks, tb.col_cls, tb.t_cls, tb.col_id),
        ('FK_KitchenPreparationLocks_MealDays_MealDayId', tb.t_locks, tb.col_day, tb.t_days, tb.col_id),
        ('FK_KitchenPreparationLocks_PortionSettlements_SettlementId', tb.t_locks, tb.col_settle, tb.t_settle, tb.col_id),
        ('FK_FoodSamples_ServedDishes_ServedDishId', tb.t_samples, tb.col_served_dish, tb.t_dish, tb.col_id),
        ('FK_FoodSamplePhotos_FoodSamples_FoodSampleId', tb.t_sample_photos, tb.col_sample, tb.t_samples, tb.col_id),
        ('FK_CookingPreparations_Classes_ClassId', tb.t_prep, tb.col_cls, tb.t_cls, tb.col_id),
        ('FK_CookingPreparations_MealDays_MealDayId', tb.t_prep, tb.col_day, tb.t_days, tb.col_id),
        ('FK_CookingPreparations_MenuVersions_MenuVersionId', tb.t_prep, tb.col_menu_ver, tb.t_menus, tb.col_id),
        ('FK_CookingPreparations_PortionSettlements_SettlementId', tb.t_prep, tb.col_settle, tb.t_settle, tb.col_id)
    ) AS e(con_name, child_tbl, expected_child_cols, parent_tbl, expected_parent_cols)
    LEFT JOIN pg_constraint con
        ON con.conname = e.con_name
       AND con.contype = 'f'
       AND con.connamespace = (SELECT oid FROM pg_namespace WHERE nspname = tb.schema_name)
    LEFT JOIN pg_class child_rel ON child_rel.oid = con.conrelid
    LEFT JOIN pg_class parent_rel ON parent_rel.oid = con.confrelid
),
fk_checks AS (
    SELECT
        COUNT(*) FILTER (WHERE
            f.actual_child_tbl = f.child_tbl
            AND f.actual_parent_tbl = f.parent_tbl
            AND f.actual_child_cols = f.expected_child_cols
            AND f.actual_parent_cols = f.expected_parent_cols
            AND f.convalidated
            AND f.confdeltype = 'r') AS valid_fk_count
    FROM fk_raw f
),
ck_checks AS (
    SELECT
        COUNT(*) FILTER (WHERE
            con.oid IS NOT NULL
            AND con.convalidated
            AND rel.relname = e.tbl_name
            AND regexp_replace(pg_get_constraintdef(con.oid), '[()\s]+', '', 'g') = e.expected_def_norm) AS valid_ck_count
    FROM tbls tb
    CROSS JOIN LATERAL (VALUES
        ('CK_ServingVersions_CookedPortions_Positive', tb.t_srv, 'CHECK"CookedPortions"ISNULLOR"CookedPortions">0'),
        ('CK_ServingVersions_MealServedPortions_NonNegative', tb.t_srv, 'CHECK"MealServedPortions"ISNULLOR"MealServedPortions">=0'),
        ('CK_ServedDishes_DishCookedPortions_Positive', tb.t_dish, 'CHECK"DishCookedPortions"ISNULLOR"DishCookedPortions">0'),
        ('CK_ServedDishes_ServedPortions_NonNegative', tb.t_dish, 'CHECK"ServedPortions">=0'),
        ('CK_PortionAmendmentResolutions_Outcome', tb.t_res, 'CHECK"Outcome"::text=ANYARRAY[''APPROVED''::charactervarying,''REJECTED''::charactervarying,''EXPIRED''::charactervarying]::text[]'),
        ('CK_PortionAmendmentResolutions_Approved_Outcome_Consistent', tb.t_res, 'CHECK"Approved"=trueAND"Outcome"::text=''APPROVED''::textOR"Approved"=falseAND"Outcome"::text=ANYARRAY[''REJECTED''::charactervarying,''EXPIRED''::charactervarying]::text[]')
    ) AS e(con_name, tbl_name, expected_def_norm)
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
        ('IX_FoodSamplePhotos_FoodSampleId', tb.t_sample_photos, FALSE, tb.col_sample, FALSE, ''),
        ('IX_FoodSamples_Code', tb.t_samples, TRUE, 'Code', FALSE, ''),
        ('IX_FoodSamples_ServedDishId', tb.t_samples, FALSE, tb.col_served_dish, FALSE, ''),
        ('IX_CookingPreparations_ClassId', tb.t_prep, FALSE, tb.col_cls, FALSE, ''),
        ('IX_CookingPreparations_MealDayId_ClassId_Revision', tb.t_prep, TRUE, format('%s,%s,Revision', tb.col_day, tb.col_cls), FALSE, ''),
        ('IX_CookingPreparations_MenuVersionId', tb.t_prep, FALSE, tb.col_menu_ver, FALSE, ''),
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
         WHERE to_regclass(quote_ident(tb.schema_name) || '.' || quote_ident(nt.tbl_name)) IS NOT NULL) AS new_tables,
        (SELECT valid_col_count FROM col_checks) AS new_columns,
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
    c.*,
    array_to_string(
        array_remove(ARRAY[
            CASE WHEN c.applied_target_migrations <> 3 THEN 'applied_target_migrations' END,
            CASE WHEN c.outcome_violations <> 0 THEN 'outcome_violations' END,
            CASE WHEN c.new_tables <> 4 THEN 'new_tables' END,
            CASE WHEN c.new_columns <> 5 THEN 'new_columns' END,
            CASE WHEN c.validated_fks <> 9 THEN 'validated_fks' END,
            CASE WHEN c.validated_cks <> 6 THEN 'validated_cks' END,
            CASE WHEN c.legacy_positive_ck_count <> 0 THEN 'legacy_positive_ck_count' END,
            CASE WHEN c.valid_indexes <> 11 THEN 'valid_indexes' END,
            CASE WHEN c.intact_monthly_report_triggers <> 5 THEN 'intact_monthly_report_triggers' END
        ], NULL),
        ', '
    ) AS failed_checks,
    CASE
        WHEN c.applied_target_migrations = 3
         AND c.outcome_violations = 0
         AND c.new_tables = 4
         AND c.new_columns = 5
         AND c.validated_fks = 9
         AND c.validated_cks = 6
         AND c.legacy_positive_ck_count = 0
         AND c.valid_indexes = 11
         AND c.intact_monthly_report_triggers = 5
        THEN 'PASS'
        ELSE 'FAIL'
    END AS overall_status
FROM checks c;
