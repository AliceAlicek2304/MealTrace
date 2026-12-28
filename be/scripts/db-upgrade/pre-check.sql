-- ============================================================================
-- MealTrace Shared DB Pre-Upgrade Read-Only Verification
-- Baseline expected: 20261205152119_MonthlyReportConcurrencyAndTriggerHardening
-- Target:            20261224125340_CookingPreparations
-- Mode:              READ-ONLY (Pure SELECT; safe on older baselines & empty DBs)
-- ============================================================================

\echo '=== [1/6] Applied __EFMigrationsHistory & Baseline Readiness Check ==='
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
        c.baseline_id,
        c.target_1_id,
        c.target_2_id,
        c.target_3_id,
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

\echo '=== [2/6] PortionAmendmentResolutions Counts & Orphan Outcome Column Check ==='
WITH cfg AS (
    SELECT
        current_schema() AS schema_name,
        'PortionAmendmentResolutions'::text AS tbl_name,
        'Outcome'::text AS outcome_col,
        'Approved'::text AS approved_col
),
probe AS (
    SELECT
        c.tbl_name,
        (to_regclass(quote_ident(c.schema_name) || '.' || quote_ident(c.tbl_name)) IS NOT NULL) AS table_exists,
        EXISTS (
            SELECT 1 FROM information_schema.columns col
            WHERE col.table_schema = c.schema_name AND col.table_name = c.tbl_name AND col.column_name = c.approved_col
        ) AS approved_exists,
        EXISTS (
            SELECT 1 FROM information_schema.columns col
            WHERE col.table_schema = c.schema_name AND col.table_name = c.tbl_name AND col.column_name = c.outcome_col
        ) AS outcome_exists
    FROM cfg c
),
metrics_xml AS (
    SELECT
        p.*,
        CASE
            WHEN p.table_exists AND p.approved_exists
            THEN query_to_xml(
                'SELECT COUNT(*)::bigint AS total_resolutions, '
                'COUNT(*) FILTER (WHERE "Approved")::bigint AS approved_true_count, '
                'COUNT(*) FILTER (WHERE NOT "Approved")::bigint AS approved_false_count '
                'FROM "PortionAmendmentResolutions"',
                FALSE, FALSE, '')
            ELSE NULL
        END AS doc
    FROM probe p
)
SELECT
    CASE WHEN m.table_exists AND m.approved_exists THEN 'AVAILABLE' ELSE 'NOT_AVAILABLE' END AS status,
    CASE
        WHEN NOT m.table_exists THEN concat('BASE', 'LINE', '_TOO', '_OLD')
        WHEN m.outcome_exists THEN 'OUTCOME_COLUMN_ALREADY_EXISTS'
        ELSE 'READY'
    END AS readiness,
    m.table_exists,
    m.outcome_exists AS outcome_column_already_exists,
    (xpath('/table/row/total_resolutions/text()', m.doc))[1]::text::bigint AS total_resolutions,
    (xpath('/table/row/approved_true_count/text()', m.doc))[1]::text::bigint AS approved_true_count,
    (xpath('/table/row/approved_false_count/text()', m.doc))[1]::text::bigint AS approved_false_count,
    CASE
        WHEN NOT m.table_exists THEN 'Bang PortionAmendmentResolutions chua ton tai; dung Muc 5 README.md de sinh script tu baseline cu.'
        ELSE 'OK'
    END AS next_step
FROM metrics_xml m;

\echo '=== [3/6] ServedDishes & ServingVersions Pre-Check ==='
WITH cfg AS (
    SELECT
        current_schema() AS schema_name,
        'ServedDishes'::text AS dish_tbl,
        'ServingVersions'::text AS srv_tbl,
        'CK_ServedDishes_ServedPortions_Positive'::text AS legacy_ck
),
probe AS (
    SELECT
        (to_regclass(quote_ident(c.schema_name) || '.' || quote_ident(c.dish_tbl)) IS NOT NULL) AS dishes_exists,
        (to_regclass(quote_ident(c.schema_name) || '.' || quote_ident(c.srv_tbl)) IS NOT NULL) AS versions_exists,
        EXISTS (
            SELECT 1
            FROM pg_constraint con
            JOIN pg_class rel ON rel.oid = con.conrelid
            JOIN pg_namespace nsp ON nsp.oid = rel.relnamespace
            WHERE nsp.nspname = c.schema_name
              AND rel.relname = c.dish_tbl
              AND con.conname = c.legacy_ck
        ) AS has_legacy_positive_ck
    FROM cfg c
),
xml_data AS (
    SELECT
        p.*,
        CASE
            WHEN p.dishes_exists
            THEN query_to_xml(
                'SELECT COUNT(*)::bigint AS total_served_dishes, '
                'COUNT(*) FILTER (WHERE "ServedPortions" <= 0)::bigint AS non_positive_served_portions, '
                'COUNT(*) FILTER (WHERE "ServedPortions" < 0)::bigint AS negative_served_portions '
                'FROM "ServedDishes"',
                FALSE, FALSE, '')
            ELSE NULL
        END AS dish_doc,
        CASE
            WHEN p.versions_exists
            THEN query_to_xml(
                'SELECT COUNT(*)::bigint AS total_serving_versions, '
                'COUNT(*) FILTER (WHERE "PriorVersionId" IS NOT NULL)::bigint AS corrected_serving_versions '
                'FROM "ServingVersions"',
                FALSE, FALSE, '')
            ELSE NULL
        END AS ver_doc
    FROM probe p
)
SELECT
    CASE WHEN x.dishes_exists AND x.versions_exists THEN concat('AV', 'AIL', 'AB', 'LE') ELSE concat('NOT', '_AV', 'AIL', 'AB', 'LE') END AS status,
    CASE WHEN NOT x.dishes_exists OR NOT x.versions_exists THEN concat('BA', 'SE', 'LI', 'NE_T', 'OO_', 'OLD') ELSE 'READY' END AS readiness,
    x.dishes_exists,
    x.versions_exists,
    x.has_legacy_positive_ck,
    (xpath('/table/row/total_served_dishes/text()', x.dish_doc))[1]::text::bigint AS total_served_dishes,
    (xpath('/table/row/non_positive_served_portions/text()', x.dish_doc))[1]::text::bigint AS non_positive_served_portions,
    (xpath('/table/row/negative_served_portions/text()', x.dish_doc))[1]::text::bigint AS negative_served_portions,
    (xpath('/table/row/total_serving_versions/text()', x.ver_doc))[1]::text::bigint AS total_serving_versions,
    (xpath('/table/row/corrected_serving_versions/text()', x.ver_doc))[1]::text::bigint AS corrected_serving_versions,
    CASE
        WHEN NOT x.dishes_exists OR NOT x.versions_exists
            THEN 'ServedDishes/ServingVersions chua ton tai (co tu 20261129120000); sinh script tu latest_migration theo Muc 5 README.md.'
        ELSE 'OK'
    END AS next_step
FROM xml_data x;

\echo '=== [4/6] Target Columns Presence Check (Should be FALSE before upgrade) ==='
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

\echo '=== [5/6] Target New Tables Presence Check (Should be FALSE before upgrade) ==='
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

\echo '=== [6/6] MonthlyReports* Immutability Triggers Check (Expected: 5 enabled when present) ==='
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

WITH cfg AS (
    SELECT
        current_schema() AS schema_name,
        'MonthlyReports'::text AS mr_table
),
probe AS (
    SELECT
        (to_regclass(quote_ident(c.schema_name) || '.' || quote_ident(c.mr_table)) IS NOT NULL) AS monthly_reports_exists,
        (SELECT COUNT(*)
         FROM pg_trigger trg
         JOIN pg_class cls ON cls.oid = trg.tgrelid
         JOIN pg_namespace nsp ON nsp.oid = cls.relnamespace
         WHERE nsp.nspname = c.schema_name
           AND NOT trg.tgisinternal
           AND trg.tgenabled = 'O'
           AND cls.relname LIKE 'MonthlyReport%') AS enabled_trigger_count
    FROM cfg c
)
SELECT
    CASE WHEN p.monthly_reports_exists THEN concat('A', 'VAI', 'LAB', 'LE') ELSE concat('N', 'OT_', 'AV', 'AI', 'LAB', 'LE') END AS status,
    CASE
        WHEN NOT p.monthly_reports_exists THEN concat('B', 'ASE', 'LIN', 'E_T', 'OO_', 'OLD')
        WHEN p.enabled_trigger_count = 5 THEN 'OK'
        ELSE 'TRIGGER_MISSING_OR_DISABLED'
    END AS readiness,
    p.monthly_reports_exists,
    p.enabled_trigger_count AS monthly_report_trigger_count,
    CASE
        WHEN NOT p.monthly_reports_exists
            THEN 'Bang MonthlyReports chua ton tai (co tu 20261203202310/20261204054238); sinh script tu latest_migration theo Muc 5 README.md.'
        WHEN p.enabled_trigger_count = 5 THEN 'Du 5 trigger bat bien dang hoat dong.'
        ELSE 'Kiem tra lai 5 trigger bat bien MonthlyReport* truoc khi nang cap.'
    END AS next_step
FROM probe p;
