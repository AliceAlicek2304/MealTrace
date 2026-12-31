-- ============================================================================
-- MealTrace Shared DB Pre-Upgrade Read-Only Verification
-- Baseline expected: 20261205152119_MonthlyReportConcurrencyAndTriggerHardening
-- Target:            20261224125340_CookingPreparations
-- Mode:              READ-ONLY (Pure SELECT; safe on older baselines & empty DBs)
-- ============================================================================

\echo '=== [1/4] Applied __EFMigrationsHistory & Baseline Readiness Check ==='
WITH cfg AS (
    SELECT
        current_schema() AS schema_name,
        '__EFMigrationsHistory'::text AS history_table
),
hist_xml AS (
    SELECT
        CASE
            WHEN to_regclass(quote_ident(c.schema_name) || '.' || quote_ident(c.history_table)) IS NOT NULL
            THEN query_to_xml(
                'SELECT "MigrationId", "ProductVersion" FROM "__EFMigrationsHistory" ORDER BY "MigrationId" ASC',
                FALSE, FALSE, '')
            ELSE NULL
        END AS doc
    FROM cfg c
)
SELECT
    x.migration_id AS "MigrationId",
    x.product_version AS "ProductVersion"
FROM hist_xml h
CROSS JOIN xmltable(
    '/table/row'
    PASSING h.doc
    COLUMNS
        migration_id text PATH 'MigrationId',
        product_version text PATH 'ProductVersion'
) AS x
WHERE h.doc IS NOT NULL
ORDER BY x.migration_id ASC;

WITH cfg AS (
    SELECT
        current_schema() AS schema_name,
        '__EFMigrationsHistory'::text AS history_table,
        '20261205152119_MonthlyReportConcurrencyAndTriggerHardening'::text AS baseline_id,
        '20261218160323_Wf0304ServingAndPreparationLock'::text AS target_1_id,
        '20261224122510_KitchenFoodSamples'::text AS target_2_id,
        '20261224125340_CookingPreparations'::text AS target_3_id
),
expected_baseline(migration_id) AS (
    VALUES
        ('20260930031430_InitialCreate'),
        ('20260930035843_IdentityAndScopes'),
        ('20260930070224_CoreMealWorkflow'),
        ('20260930071648_WorkflowSettlementState'),
        ('20260930084157_PhoneAccountLogin'),
        ('20260930092631_RetireNutritionAndAccountingRoles'),
        ('20260930093628_AccountPasswordResetAudit'),
        ('20260930142728_StudentEnrollmentHistory'),
        ('20260930161118_MealExceptionAudit'),
        ('20260930165857_AcademicYearMealOptOut'),
        ('20261001114347_MealOperatingCalendar'),
        ('20261001122617_PortionAmendmentWorkflow'),
        ('20261006054822_BatchPortionAmendments'),
        ('20261009010829_ParentSignupWhatsAppOtp'),
        ('20261009054953_ParentChildLinkRequests'),
        ('20261009061038_ParentLinkRevocation'),
        ('20261009110136_StudentBirthAndGender'),
        ('20261009130125_StudentImportHistory'),
        ('20261012162538_KitchenSettlementAcknowledgement'),
        ('20261018172929_KitchenAcknowledgedSnapshot'),
        ('20261018173502_KitchenAcknowledgementUniqueness'),
        ('20261028090000_KitchenV13Nutrition'),
        ('20261118100000_KitchenSourcesMenusEstimates'),
        ('20261129090000_TeacherAttendance'),
        ('20261129120000_ServingVersionGraph'),
        ('20261130192444_ServingGraphIntegrityConstraints'),
        ('20261202122951_ServingPhotoEvidence'),
        ('20261203000000_ServingGraphPostPhotoReconciliation'),
        ('20261203202310_MonthlyReportDraft'),
        ('20261204054238_MonthlyReportApproval'),
        ('20261204122942_MonthlyReportRecomputedInspectorScope'),
        ('20261205152119_MonthlyReportConcurrencyAndTriggerHardening')
),
hist_xml AS (
    SELECT
        (to_regclass(quote_ident(c.schema_name) || '.' || quote_ident(c.history_table)) IS NOT NULL) AS has_history_table,
        CASE
            WHEN to_regclass(quote_ident(c.schema_name) || '.' || quote_ident(c.history_table)) IS NOT NULL
            THEN query_to_xml(
                'SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId" ASC',
                FALSE, FALSE, '')
            ELSE NULL
        END AS doc
    FROM cfg c
),
applied AS (
    SELECT x.migration_id
    FROM hist_xml h
    CROSS JOIN xmltable(
        '/table/row'
        PASSING h.doc
        COLUMNS migration_id text PATH 'MigrationId'
    ) AS x
    WHERE h.doc IS NOT NULL
),
summary AS (
    SELECT
        (SELECT h.has_history_table FROM hist_xml h) AS has_history_table,
        (SELECT a.migration_id FROM applied a ORDER BY a.migration_id DESC LIMIT 1) AS latest_migration,
        (SELECT COUNT(*) FROM applied) AS total_applied_migrations,
        (SELECT COUNT(*) FROM applied a JOIN expected_baseline b ON b.migration_id = a.migration_id) AS applied_baseline_count,
        EXISTS (SELECT 1 FROM applied a JOIN cfg c ON a.migration_id = c.baseline_id) AS has_20261205_baseline,
        EXISTS (SELECT 1 FROM applied a JOIN cfg c ON a.migration_id = c.target_1_id) AS already_has_20261218_wf0304,
        EXISTS (SELECT 1 FROM applied a JOIN cfg c ON a.migration_id = c.target_2_id) AS already_has_20261224_food_samples,
        EXISTS (SELECT 1 FROM applied a JOIN cfg c ON a.migration_id = c.target_3_id) AS already_has_20261224_cooking_prep,
        (SELECT COUNT(*)
         FROM applied a
         CROSS JOIN cfg c
         WHERE a.migration_id NOT IN (SELECT b.migration_id FROM expected_baseline b)
           AND a.migration_id NOT IN (c.target_1_id, c.target_2_id, c.target_3_id)) AS unrecognized_migration_count
)
SELECT
    s.*,
    CASE
        WHEN NOT s.has_history_table OR s.total_applied_migrations = 0 THEN 'UNINITIALIZED'
        WHEN s.unrecognized_migration_count > 0
          OR (s.has_20261205_baseline AND s.applied_baseline_count < 32)
          OR (s.already_has_20261224_cooking_prep AND (NOT s.already_has_20261224_food_samples OR NOT s.already_has_20261218_wf0304))
          OR (s.already_has_20261224_food_samples AND NOT s.already_has_20261218_wf0304) THEN 'INCONSISTENT_HISTORY'
        WHEN NOT s.has_20261205_baseline THEN 'BASELINE_TOO_OLD'
        WHEN s.already_has_20261218_wf0304 AND s.already_has_20261224_food_samples AND s.already_has_20261224_cooking_prep THEN 'ALREADY_UP_TO_DATE'
        WHEN s.already_has_20261218_wf0304 OR s.already_has_20261224_food_samples OR s.already_has_20261224_cooking_prep THEN 'PARTIAL_UPGRADE_RESUME'
        ELSE 'READY_FROM_20261205'
    END AS readiness_status,
    CASE
        WHEN NOT s.has_history_table OR s.total_applied_migrations = 0
            THEN 'CSDL chua khoi tao EF Core; chay dotnet ef database update truoc.'
        WHEN s.unrecognized_migration_count > 0
          OR (s.has_20261205_baseline AND s.applied_baseline_count < 32)
          OR (s.already_has_20261224_cooking_prep AND (NOT s.already_has_20261224_food_samples OR NOT s.already_has_20261218_wf0304))
          OR (s.already_has_20261224_food_samples AND NOT s.already_has_20261218_wf0304)
            THEN 'Dung nang cap: __EFMigrationsHistory khong khop chuoi migration chuan cua main.'
        WHEN NOT s.has_20261205_baseline
            THEN format('KHONG chay upgrade-from-20261205.sql. Hay sinh script tu %s theo Muc 5 README.md.', s.latest_migration)
        WHEN s.already_has_20261218_wf0304 AND s.already_has_20261224_food_samples AND s.already_has_20261224_cooking_prep
            THEN 'Da nang cap du 3 migration dich; co the chay post-check.sql de xac nhan.'
        WHEN s.already_has_20261218_wf0304 OR s.already_has_20261224_food_samples
            THEN 'Nang cap do dang; co the chay lai upgrade-from-20261205.sql de noi tiep phan con thieu.'
        ELSE 'San sang backup va chay upgrade-from-20261205.sql.'
    END AS recommended_next_step
FROM summary s;

\echo '=== [2/4] Unified Baseline Table & Trigger Readiness Probes ==='
WITH cfg AS (
    SELECT
        current_schema() AS schema_name,
        'AVAILABLE'::text AS s_avail,
        'NOT_AVAILABLE'::text AS s_not_avail,
        'BASELINE_TOO_OLD'::text AS s_too_old,
        'READY'::text AS s_ready,
        'PortionAmendmentResolutions'::text AS t_res,
        'ServedDishes'::text AS t_dishes,
        'ServingVersions'::text AS t_srv,
        'MonthlyReports'::text AS t_mr
),
probe AS (
    SELECT
        c.*,
        (to_regclass(quote_ident(c.schema_name) || '.' || quote_ident(c.t_res)) IS NOT NULL) AS res_exists,
        EXISTS (
            SELECT 1 FROM information_schema.columns col
            WHERE col.table_schema = c.schema_name AND col.table_name = c.t_res AND col.column_name = 'Approved'
        ) AS approved_exists,
        EXISTS (
            SELECT 1 FROM information_schema.columns col
            WHERE col.table_schema = c.schema_name AND col.table_name = c.t_res AND col.column_name = 'Outcome'
        ) AS outcome_exists,
        (to_regclass(quote_ident(c.schema_name) || '.' || quote_ident(c.t_dishes)) IS NOT NULL) AS dishes_exists,
        (to_regclass(quote_ident(c.schema_name) || '.' || quote_ident(c.t_srv)) IS NOT NULL) AS versions_exists,
        EXISTS (
            SELECT 1
            FROM pg_constraint con
            JOIN pg_class rel ON rel.oid = con.conrelid
            JOIN pg_namespace nsp ON nsp.oid = rel.relnamespace
            WHERE nsp.nspname = c.schema_name
              AND rel.relname = c.t_dishes
              AND con.conname = 'CK_ServedDishes_ServedPortions_Positive'
        ) AS has_legacy_positive_ck,
        (to_regclass(quote_ident(c.schema_name) || '.' || quote_ident(c.t_mr)) IS NOT NULL) AS mr_exists,
        (SELECT COUNT(*)::bigint
         FROM pg_trigger trg
         JOIN pg_class cls ON cls.oid = trg.tgrelid
         JOIN pg_namespace nsp ON nsp.oid = cls.relnamespace
         WHERE nsp.nspname = c.schema_name
           AND NOT trg.tgisinternal
           AND trg.tgenabled = 'O'
           AND cls.relname LIKE 'MonthlyReport%') AS enabled_mr_triggers
    FROM cfg c
),
xml_probes AS (
    SELECT
        p.*,
        CASE
            WHEN p.res_exists AND p.approved_exists
            THEN query_to_xml(
                'SELECT COUNT(*)::bigint AS total_res, '
                'COUNT(*) FILTER (WHERE "Approved")::bigint AS approved_true, '
                'COUNT(*) FILTER (WHERE NOT "Approved")::bigint AS approved_false '
                'FROM "PortionAmendmentResolutions"',
                FALSE, FALSE, '')
            ELSE NULL
        END AS res_doc,
        CASE
            WHEN p.dishes_exists
            THEN query_to_xml(
                'SELECT COUNT(*)::bigint AS total_dishes, '
                'COUNT(*) FILTER (WHERE "ServedPortions" <= 0)::bigint AS non_positive, '
                'COUNT(*) FILTER (WHERE "ServedPortions" < 0)::bigint AS negative '
                'FROM "ServedDishes"',
                FALSE, FALSE, '')
            ELSE NULL
        END AS dish_doc,
        CASE
            WHEN p.versions_exists
            THEN query_to_xml(
                'SELECT COUNT(*)::bigint AS total_versions, '
                'COUNT(*) FILTER (WHERE "PriorVersionId" IS NOT NULL)::bigint AS corrected_versions '
                'FROM "ServingVersions"',
                FALSE, FALSE, '')
            ELSE NULL
        END AS ver_doc
    FROM probe p
),
rows_out AS (
    SELECT
        1 AS sort_ord,
        x.t_res AS check_area,
        CASE WHEN x.res_exists AND x.approved_exists THEN x.s_avail ELSE x.s_not_avail END AS status,
        CASE
            WHEN NOT x.res_exists OR NOT x.approved_exists THEN x.s_too_old
            WHEN x.outcome_exists THEN 'OUTCOME_COLUMN_ALREADY_EXISTS'
            ELSE x.s_ready
        END AS readiness,
        CASE
            WHEN x.res_exists AND x.approved_exists THEN format(
                'total=%s, approved_true=%s, approved_false=%s, outcome_exists=%s',
                (xpath('/table/row/total_res/text()', x.res_doc))[1]::text,
                (xpath('/table/row/approved_true/text()', x.res_doc))[1]::text,
                (xpath('/table/row/approved_false/text()', x.res_doc))[1]::text,
                x.outcome_exists
            )
            ELSE 'table_exists=false'
        END AS metrics_summary,
        CASE
            WHEN NOT x.res_exists OR NOT x.approved_exists
                THEN 'Bang PortionAmendmentResolutions chua ton tai; sinh script tu latest_migration theo Muc 5 README.md.'
            WHEN x.outcome_exists
                THEN 'Cot Outcome da ton tai (kiem tra M1 da chay hay chua).'
            ELSE 'San sang backfill Outcome.'
        END AS next_step
    FROM xml_probes x
    UNION ALL
    SELECT
        2 AS sort_ord,
        format('%s & %s', x.t_dishes, x.t_srv) AS check_area,
        CASE WHEN x.dishes_exists AND x.versions_exists THEN x.s_avail ELSE x.s_not_avail END AS status,
        CASE WHEN NOT x.dishes_exists OR NOT x.versions_exists THEN x.s_too_old ELSE x.s_ready END AS readiness,
        CASE
            WHEN x.dishes_exists AND x.versions_exists THEN format(
                'served_dishes=%s, non_positive=%s, negative=%s, legacy_positive_ck=%s, serving_versions=%s, corrected=%s',
                (xpath('/table/row/total_dishes/text()', x.dish_doc))[1]::text,
                (xpath('/table/row/non_positive/text()', x.dish_doc))[1]::text,
                (xpath('/table/row/negative/text()', x.dish_doc))[1]::text,
                x.has_legacy_positive_ck,
                (xpath('/table/row/total_versions/text()', x.ver_doc))[1]::text,
                (xpath('/table/row/corrected_versions/text()', x.ver_doc))[1]::text
            )
            ELSE format('dishes_exists=%s, versions_exists=%s', x.dishes_exists, x.versions_exists)
        END AS metrics_summary,
        CASE
            WHEN NOT x.dishes_exists OR NOT x.versions_exists
                THEN 'ServedDishes/ServingVersions chua ton tai (co tu 20261129120000); sinh script tu latest_migration theo Muc 5 README.md.'
            ELSE 'San sang noi constraint CHECK ServedDishes/ServingVersions.'
        END AS next_step
    FROM xml_probes x
    UNION ALL
    SELECT
        3 AS sort_ord,
        'MonthlyReports* triggers' AS check_area,
        CASE WHEN x.mr_exists THEN x.s_avail ELSE x.s_not_avail END AS status,
        CASE
            WHEN NOT x.mr_exists THEN x.s_too_old
            WHEN x.enabled_mr_triggers = 5 THEN x.s_ready
            ELSE 'TRIGGER_MISSING_OR_DISABLED'
        END AS readiness,
        format('monthly_reports_exists=%s, enabled_triggers=%s/5', x.mr_exists, x.enabled_mr_triggers) AS metrics_summary,
        CASE
            WHEN NOT x.mr_exists
                THEN 'Bang MonthlyReports chua ton tai (co tu 20261203202310/20261204054238); sinh script tu latest_migration theo Muc 5 README.md.'
            WHEN x.enabled_mr_triggers = 5 THEN 'Du 5 trigger bat bien dang hoat dong.'
            ELSE 'Kiem tra lai 5 trigger bat bien MonthlyReport* truoc khi nang cap.'
        END AS next_step
    FROM xml_probes x
)
SELECT
    check_area,
    status,
    readiness,
    metrics_summary,
    next_step
FROM rows_out
ORDER BY sort_ord ASC;

\echo '=== [3/4] Target Columns Presence Check (Should be FALSE before upgrade) ==='
WITH cfg AS (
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
        FROM information_schema.columns col
        WHERE col.table_schema = c.schema_name
          AND col.table_name = t.table_name
          AND col.column_name = t.column_name
    ) AS column_exists
FROM cfg c
CROSS JOIN LATERAL (VALUES
    (c.t_srv, 'CookedPortions'),
    (c.t_srv, 'MealServedPortions'),
    (c.t_srv, 'VarianceReason'),
    (c.t_dish, 'DishCookedPortions'),
    (c.t_res, 'Outcome')
) AS t(table_name, column_name)
ORDER BY t.table_name ASC, t.column_name ASC;

\echo '=== [4/4] Target New Tables Presence Check (Should be FALSE before upgrade) ==='
SELECT
    t.table_name,
    (to_regclass(quote_ident(current_schema()) || '.' || quote_ident(t.table_name)) IS NOT NULL) AS table_exists
FROM (VALUES
    ('KitchenPreparationLocks'),
    ('FoodSamples'),
    ('FoodSamplePhotos'),
    ('CookingPreparations')
) AS t(table_name)
ORDER BY t.table_name ASC;
