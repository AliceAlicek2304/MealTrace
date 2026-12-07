-- MealTrace W06-06 Three-Year Synthetic Dataset Seeder (PostgreSQL 18)
-- ENGINEERING REHEARSAL ONLY — NEVER RUN AGAINST DEV / STAGING / PRODUCTION / GOLDEN.
-- Expects psql variables:
--   :password_hash  (ASP.NET Core Identity v3 PBKDF2-HMAC-SHA512 hash generated at runtime)
--   :grant_expires  (YYYY-MM-DD >= SchoolTime.Today + 30 days)
--   :run_sentinel   (per-run 32-char hex token stamped on COMMENT ON DATABASE mealtrace_perf_3y)
-- Deterministic UUIDs via md5('mt3y:<namespace>:<key>')::uuid guarantee zero collisions and valid FKs.

\set ON_ERROR_STOP on

BEGIN;

-- =============================================================================
-- 0. HARD SQL PREFLIGHT GUARD (FAIL-CLOSED BEFORE ANY DATA MUTATION)
-- =============================================================================
SELECT set_config('mealtrace.expected_run_sentinel', :'run_sentinel', true);

DO $$
DECLARE
    v_db            text := current_database();
    v_user          text := current_user;
    v_server_addr   inet := inet_server_addr();
    v_version_num   int  := current_setting('server_version_num')::int;
    v_sentinel_arg  text := current_setting('mealtrace.expected_run_sentinel', true);
    v_db_comment    text;
    v_expected_cmt  text;
BEGIN
    IF v_db IS DISTINCT FROM 'mealtrace_perf_3y' THEN
        RAISE EXCEPTION USING
            ERRCODE = 'P0001',
            MESSAGE = format('W06-06 PREFLIGHT ABORT: Refusing to seed database "%s". Only dedicated rehearsal database "mealtrace_perf_3y" is allowed.', COALESCE(v_db, '<null>'));
    END IF;

    IF v_server_addr IS NULL OR host(v_server_addr) IS DISTINCT FROM '127.0.0.1' THEN
        RAISE EXCEPTION USING
            ERRCODE = 'P0001',
            MESSAGE = format('W06-06 PREFLIGHT ABORT: Refusing non-loopback or socket connection (inet_server_addr=%s). Direct TCP connection to 127.0.0.1 is required.', COALESCE(host(v_server_addr), '<null/socket>'));
    END IF;

    IF v_version_num < 180000 OR v_version_num >= 190000 THEN
        RAISE EXCEPTION USING
            ERRCODE = 'P0001',
            MESSAGE = format('W06-06 PREFLIGHT ABORT: Refusing PostgreSQL server_version_num=%s. PostgreSQL major version 18 (180000..189999) is required.', v_version_num);
    END IF;

    IF v_user IS DISTINCT FROM 'mealtrace_w0606' THEN
        RAISE EXCEPTION USING
            ERRCODE = 'P0001',
            MESSAGE = format('W06-06 PREFLIGHT ABORT: Refusing database user "%s". Dedicated rehearsal user "mealtrace_w0606" is required.', COALESCE(v_user, '<null>'));
    END IF;

    IF v_sentinel_arg IS NULL OR length(trim(v_sentinel_arg)) < 16 OR v_sentinel_arg LIKE '%:%' THEN
        RAISE EXCEPTION USING
            ERRCODE = 'P0001',
            MESSAGE = 'W06-06 PREFLIGHT ABORT: Missing or invalid per-run sentinel (:run_sentinel must be a >=16-char token without colons).';
    END IF;

    SELECT pg_catalog.shobj_description(d.oid, 'pg_database')
      INTO v_db_comment
      FROM pg_catalog.pg_database d
     WHERE d.datname = v_db;

    v_expected_cmt := 'mealtrace:w06-06:rehearsal:sentinel=' || v_sentinel_arg;
    IF v_db_comment IS DISTINCT FROM v_expected_cmt THEN
        RAISE EXCEPTION USING
            ERRCODE = 'P0001',
            MESSAGE = format('W06-06 PREFLIGHT ABORT: Database ownership sentinel mismatch on "%s". Expected "%s", found "%s".', v_db, v_expected_cmt, COALESCE(v_db_comment, '<none>'));
    END IF;
END
$$;

-- 1. Academic Years (3 years: 2024-2025, 2025-2026, 2026-2027)
INSERT INTO "AcademicYears" ("Code", "StartDate", "EndDate") VALUES
    ('2024-2025', DATE '2024-09-02', DATE '2025-06-30'),
    ('2025-2026', DATE '2025-09-01', DATE '2026-06-30'),
    ('2026-2027', DATE '2026-09-01', DATE '2027-06-30');

-- 2. Identity Roles (4 standard roles per LD-01 / RoleNames.cs)
INSERT INTO "AspNetRoles" ("Id", "Name", "NormalizedName", "ConcurrencyStamp") VALUES
    (md5('mt3y:role:Admin')::uuid,        'ADMIN',         'ADMIN',         md5('mt3y:role:stamp:Admin')),
    (md5('mt3y:role:Teacher')::uuid,      'TEACHER',       'TEACHER',       md5('mt3y:role:stamp:Teacher')),
    (md5('mt3y:role:KitchenStaff')::uuid, 'KITCHEN_STAFF', 'KITCHEN_STAFF', md5('mt3y:role:stamp:KitchenStaff')),
    (md5('mt3y:role:Parent')::uuid,       'PARENT',        'PARENT',        md5('mt3y:role:stamp:Parent'));

-- 3. Synthetic Rehearsal Accounts (zero real PII; password injected via :password_hash)
INSERT INTO "AspNetUsers" (
    "Id", "FullName", "IsActive", "UserName", "NormalizedUserName",
    "Email", "NormalizedEmail", "EmailConfirmed", "PasswordHash",
    "SecurityStamp", "ConcurrencyStamp", "PhoneNumber", "PhoneNumberConfirmed",
    "TwoFactorEnabled", "LockoutEnd", "LockoutEnabled", "AccessFailedCount"
) VALUES
    (md5('mt3y:user:admin')::uuid,     'Quản trị viên Thử nghiệm A', TRUE,
     'admin.a@rehearsal.mealtrace.local', 'ADMIN.A@REHEARSAL.MEALTRACE.LOCAL',
     'admin.a@rehearsal.mealtrace.local', 'ADMIN.A@REHEARSAL.MEALTRACE.LOCAL',
     TRUE, :'password_hash', md5('mt3y:sec:admin'), md5('mt3y:con:admin'),
     '0900000101', TRUE, FALSE, NULL, TRUE, 0),
    (md5('mt3y:user:teacher')::uuid,   'Giáo viên Lớp Mầm 1', TRUE,
     'teacher.a@rehearsal.mealtrace.local', 'TEACHER.A@REHEARSAL.MEALTRACE.LOCAL',
     'teacher.a@rehearsal.mealtrace.local', 'TEACHER.A@REHEARSAL.MEALTRACE.LOCAL',
     TRUE, :'password_hash', md5('mt3y:sec:teacher'), md5('mt3y:con:teacher'),
     '0900000102', TRUE, FALSE, NULL, TRUE, 0),
    (md5('mt3y:user:kitchen')::uuid,   'Nhân viên Bếp Thử nghiệm K', TRUE,
     'kitchen.k@rehearsal.mealtrace.local', 'KITCHEN.K@REHEARSAL.MEALTRACE.LOCAL',
     'kitchen.k@rehearsal.mealtrace.local', 'KITCHEN.K@REHEARSAL.MEALTRACE.LOCAL',
     TRUE, :'password_hash', md5('mt3y:sec:kitchen'), md5('mt3y:con:kitchen'),
     '0900000103', TRUE, FALSE, NULL, TRUE, 0),
    (md5('mt3y:user:parent_a')::uuid,  'Phụ huynh Thử nghiệm PA', TRUE,
     'parent.a@rehearsal.mealtrace.local', 'PARENT.A@REHEARSAL.MEALTRACE.LOCAL',
     'parent.a@rehearsal.mealtrace.local', 'PARENT.A@REHEARSAL.MEALTRACE.LOCAL',
     TRUE, :'password_hash', md5('mt3y:sec:parent_a'), md5('mt3y:con:parent_a'),
     '0900000104', TRUE, FALSE, NULL, TRUE, 0),
    (md5('mt3y:user:parent_x')::uuid,  'Phụ huynh Không liên kết PX', TRUE,
     'parent.x@rehearsal.mealtrace.local', 'PARENT.X@REHEARSAL.MEALTRACE.LOCAL',
     'parent.x@rehearsal.mealtrace.local', 'PARENT.X@REHEARSAL.MEALTRACE.LOCAL',
     TRUE, :'password_hash', md5('mt3y:sec:parent_x'), md5('mt3y:con:parent_x'),
     '0900000105', TRUE, FALSE, NULL, TRUE, 0),
    (md5('mt3y:user:inspector')::uuid, 'Thanh tra An toàn Thực phẩm I', TRUE,
     'inspector.i@rehearsal.mealtrace.local', 'INSPECTOR.I@REHEARSAL.MEALTRACE.LOCAL',
     'inspector.i@rehearsal.mealtrace.local', 'INSPECTOR.I@REHEARSAL.MEALTRACE.LOCAL',
     TRUE, :'password_hash', md5('mt3y:sec:inspector'), md5('mt3y:con:inspector'),
     '0900000106', TRUE, FALSE, NULL, TRUE, 0);

INSERT INTO "AspNetUserRoles" ("UserId", "RoleId") VALUES
    (md5('mt3y:user:admin')::uuid,    md5('mt3y:role:Admin')::uuid),
    (md5('mt3y:user:teacher')::uuid,  md5('mt3y:role:Teacher')::uuid),
    (md5('mt3y:user:kitchen')::uuid,  md5('mt3y:role:KitchenStaff')::uuid),
    (md5('mt3y:user:parent_a')::uuid, md5('mt3y:role:Parent')::uuid),
    (md5('mt3y:user:parent_x')::uuid, md5('mt3y:role:Parent')::uuid);
-- Note: Inspector I intentionally has NO global staff role (LD-01), only InspectorGrant.

INSERT INTO "InspectorGrants" ("UserId", "ExpiresOn", "GrantedById", "GrantedAt") VALUES
    (md5('mt3y:user:inspector')::uuid, DATE :'grant_expires', md5('mt3y:user:admin')::uuid, TIMESTAMPTZ '2026-09-01 01:00:00+00');

-- 4. Classes (10 classes/year x 3 academic years = 30 classes)
WITH years(y_idx, code) AS (
    VALUES (1, '2024-2025'), (2, '2025-2026'), (3, '2026-2027')
),
class_names(c_idx, cname) AS (
    VALUES
        (1,  'Lớp Mầm 1'),  (2,  'Lớp Mầm 2'),  (3,  'Lớp Mầm 3'),
        (4,  'Lớp Chồi 1'), (5,  'Lớp Chồi 2'), (6,  'Lớp Chồi 3'),
        (7,  'Lớp Lá 1'),   (8,  'Lớp Lá 2'),   (9,  'Lớp Lá 3'),
        (10, 'Lớp Lá 4')
)
INSERT INTO "Classes" ("Id", "Name", "SchoolYear")
SELECT
    md5('mt3y:class:' || y.code || ':' || c.c_idx)::uuid,
    c.cname,
    y.code
FROM years y CROSS JOIN class_names c;

-- Assign Teacher TA to 2026-2027 Lớp Mầm 1 (target Class A)
INSERT INTO "TeacherAssignments" ("UserId", "ClassId") VALUES
    (md5('mt3y:user:teacher')::uuid, md5('mt3y:class:2026-2027:1')::uuid);

-- 5. Students (500 synthetic Vietnamese students across 3 cohorts)
-- Cohort 1 (1..200): 2024-2025 -> 2025-2026 -> 2026-2027 (promoted across 3 years)
-- Cohort 2 (201..300): 2024-2025 -> 2025-2026 (graduated after 2025-2026)
-- Cohort 3 (301..400): 2025-2026 -> 2026-2027
-- Cohort 4 (401..500): 2026-2027 (new intake)
WITH surnames(idx, val) AS (
    VALUES (0,'Nguyễn'),(1,'Trần'),(2,'Lê'),(3,'Phạm'),(4,'Hoàng'),(5,'Huỳnh'),(6,'Phan'),(7,'Vũ'),(8,'Đặng'),(9,'Bùi')
),
middles(idx, val) AS (
    VALUES (0,'Minh'),(1,'Gia'),(2,'Bảo'),(3,'Khánh'),(4,'Thảo'),(5,'Ngọc'),(6,'Hoàng'),(7,'Anh'),(8,'Thanh'),(9,'Phương')
),
givens(idx, val) AS (
    VALUES (0,'An'),(1,'Bình'),(2,'Châu'),(3,'Dũng'),(4,'Hà'),(5,'Huy'),(6,'Linh'),(7,'Nam'),(8,'Nhi'),(9,'Trang')
),
seq AS (
    SELECT g AS n FROM generate_series(1, 500) g
)
INSERT INTO "Students" ("Id", "FullName", "ClassId", "IsActive", "Revision", "StudentCode", "DateOfBirth", "Gender")
SELECT
    md5('mt3y:student:' || s.n)::uuid,
    sn.val || ' ' || mn.val || ' ' || gn.val || ' ' || lpad(s.n::text, 3, '0'),
    CASE
        WHEN s.n <= 200 THEN md5('mt3y:class:2026-2027:' || (((s.n - 1) % 10) + 1))::uuid
        WHEN s.n <= 300 THEN md5('mt3y:class:2024-2025:' || (((s.n - 1) % 10) + 1))::uuid
        WHEN s.n <= 400 THEN md5('mt3y:class:2025-2026:' || (((s.n - 1) % 10) + 1))::uuid
        ELSE md5('mt3y:class:2026-2027:' || (((s.n - 1) % 10) + 1))::uuid
    END,
    (s.n <= 200 OR s.n >= 301),
    1,
    'MT3Y-' || lpad(s.n::text, 4, '0'),
    DATE '2020-01-15' + ((s.n * 17) % 1000),
    CASE WHEN s.n % 2 = 0 THEN 'Female' ELSE 'Male' END
FROM seq s
JOIN surnames sn ON sn.idx = (s.n % 10)
JOIN middles  mn ON mn.idx = ((s.n / 10) % 10)
JOIN givens   gn ON gn.idx = ((s.n / 100) % 10);

-- 6. Enrollments (300/year x 3 years = 900 base enrollments + 30 historical mid-year transfers = 930 rows)
-- 2024-2025: students 1..300 (30 per class across classes 1..10)
INSERT INTO "Enrollments" (
    "Id", "StudentId", "ClassId", "StartDate", "EndDate",
    "RecordedAt", "RecordedByUserId", "Reason", "EndReason", "EndedByUserId", "EndRecordedAt"
)
SELECT
    md5('mt3y:enroll:2024-2025:' || n)::uuid,
    md5('mt3y:student:' || n)::uuid,
    md5('mt3y:class:2024-2025:' || (((n - 1) % 10) + 1))::uuid,
    DATE '2024-09-02',
    DATE '2025-06-30',
    TIMESTAMPTZ '2024-08-25 02:00:00+00',
    md5('mt3y:user:admin')::uuid,
    'Nhập học năm học 2024-2025',
    'Kết thúc năm học 2024-2025',
    md5('mt3y:user:admin')::uuid,
    TIMESTAMPTZ '2025-06-30 10:00:00+00'
FROM generate_series(1, 300) n;

-- 2025-2026: students 1..200 and 201..300 (Wait: 1..200 + 301..400 = 300 students; 201..300 also in 2025-2026 -> let's use 1..200 + 201..300 = 300 for 2025-2026? Let's make 1..100 + 201..400 = 300, or simpler: 1..200 + 301..400 = 300 for 2025-2026)
INSERT INTO "Enrollments" (
    "Id", "StudentId", "ClassId", "StartDate", "EndDate",
    "RecordedAt", "RecordedByUserId", "Reason", "EndReason", "EndedByUserId", "EndRecordedAt"
)
SELECT
    md5('mt3y:enroll:2025-2026:' || n)::uuid,
    md5('mt3y:student:' || n)::uuid,
    md5('mt3y:class:2025-2026:' || (((n - 1) % 10) + 1))::uuid,
    DATE '2025-09-01',
    DATE '2026-06-30',
    TIMESTAMPTZ '2025-08-25 02:00:00+00',
    md5('mt3y:user:admin')::uuid,
    'Xếp lớp năm học 2025-2026',
    'Kết thúc năm học 2025-2026',
    md5('mt3y:user:admin')::uuid,
    TIMESTAMPTZ '2026-06-30 10:00:00+00'
FROM (
    SELECT generate_series(1, 200) AS n
    UNION ALL
    SELECT generate_series(301, 400) AS n
) s;

-- 2026-2027: active students 1..200 + 301..400 + 401..500 -> wait: 1..100 + 301..500 = 300 active (30/class)!
-- Let's make 1..200 + 401..500 = 300 active in 2026-2027 (so 30 students in Lớp Mầm 1 = class 1!)
-- First 30 students in class 1 (n % 10 = 1) will be: 1,11,21,...,191 (20) + 401,411,...,491 (10) = 30 students!
-- And for 30 students (n = 301..330), give them a historical mid-year transfer in 2025-2026 (ended 2026-01-15, transferred to next class 2026-01-15..2026-06-30)
UPDATE "Enrollments"
SET "EndDate" = DATE '2026-01-15',
    "EndReason" = 'Chuyển lớp giữa học kỳ',
    "EndRecordedAt" = TIMESTAMPTZ '2026-01-15 00:30:00+00'
WHERE "Id" IN (SELECT md5('mt3y:enroll:2025-2026:' || n)::uuid FROM generate_series(301, 330) n);

INSERT INTO "Enrollments" (
    "Id", "StudentId", "ClassId", "StartDate", "EndDate",
    "RecordedAt", "RecordedByUserId", "Reason", "EndReason", "EndedByUserId", "EndRecordedAt"
)
SELECT
    md5('mt3y:enroll:2025-2026-xfer:' || n)::uuid,
    md5('mt3y:student:' || n)::uuid,
    md5('mt3y:class:2025-2026:' || ((n % 10) + 1))::uuid,
    DATE '2026-01-15',
    DATE '2026-06-30',
    TIMESTAMPTZ '2026-01-15 00:30:00+00',
    md5('mt3y:user:admin')::uuid,
    'Tiếp nhận chuyển lớp giữa học kỳ',
    'Kết thúc năm học 2025-2026',
    md5('mt3y:user:admin')::uuid,
    TIMESTAMPTZ '2026-06-30 10:00:00+00'
FROM generate_series(301, 330) n;

-- Active 2026-2027 enrollments (300 active students: 1..200 and 401..500; 30 per class, EndDate IS NULL)
INSERT INTO "Enrollments" (
    "Id", "StudentId", "ClassId", "StartDate", "EndDate",
    "RecordedAt", "RecordedByUserId", "Reason", "EndReason", "EndedByUserId", "EndRecordedAt"
)
SELECT
    md5('mt3y:enroll:2026-2027:' || n)::uuid,
    md5('mt3y:student:' || n)::uuid,
    md5('mt3y:class:2026-2027:' || (((n - 1) % 10) + 1))::uuid,
    DATE '2026-09-01',
    NULL,
    TIMESTAMPTZ '2026-08-25 02:00:00+00',
    md5('mt3y:user:admin')::uuid,
    'Nhập học năm học 2026-2027',
    NULL, NULL, NULL
FROM (
    SELECT generate_series(1, 200) AS n
    UNION ALL
    SELECT generate_series(401, 500) AS n
) s;

-- Mark students 301..400 inactive since they graduated/left after 2025-2026 (only 1..200 & 401..500 active)
UPDATE "Students" SET "IsActive" = FALSE WHERE "Id" IN (
    SELECT md5('mt3y:student:' || n)::uuid FROM generate_series(201, 400) n
);

-- Link Parent PA to Student 1 (Child CA in 2026-2027 Lớp Mầm 1)
INSERT INTO "ParentStudents" ("UserId", "StudentId") VALUES
    (md5('mt3y:user:parent_a')::uuid, md5('mt3y:student:1')::uuid);

-- 7. Ingredients (12 Vietnamese items) + 24 IngredientVersions (v1 + v2 historical revisions)
WITH ing_data(idx, name, unit, kcal, pro, fat, carb, edible, gml, price) AS (
    VALUES
        (1,  'Trứng gà ta tươi',          'g',  155.000, 12.600, 10.600,  1.100, 0.8900, NULL::numeric(8,4),  58000.00),
        (2,  'Thịt heo nạc vai sạch',     'g',  143.000, 20.500,  6.500,  0.000, 0.9500, NULL::numeric(8,4), 135000.00),
        (3,  'Gạo tẻ thơm ST25',          'g',  345.000,  6.800,  0.600, 77.200, 1.0000, NULL::numeric(8,4),  32000.00),
        (4,  'Rau cải ngọt hữu cơ',       'g',   16.000,  1.800,  0.200,  2.100, 0.8200, NULL::numeric(8,4),  28000.00),
        (5,  'Dầu ăn thực vật tinh luyện','ml', 884.000,  0.000, 99.800,  0.000, 1.0000, 0.9200,              54000.00),
        (6,  'Cá hồi phi lê tươi',        'g',  208.000, 20.400, 13.400,  0.000, 0.9600, NULL::numeric(8,4), 320000.00),
        (7,  'Đậu phụ non truyền thống',  'g',   76.000,  8.100,  4.800,  1.900, 1.0000, NULL::numeric(8,4),  24000.00),
        (8,  'Sữa tươi tiệt trùng',       'ml',  61.000,  3.200,  3.300,  4.800, 1.0000, 1.0300,              36000.00),
        (9,  'Cà rốt Đà Lạt hữu cơ',      'g',   41.000,  0.900,  0.200,  9.600, 0.8500, NULL::numeric(8,4),  25000.00),
        (10, 'Bí đỏ hồ lô chín',          'g',   26.000,  1.000,  0.100,  6.500, 0.8000, NULL::numeric(8,4),  22000.00),
        (11, 'Tôm sú tươi bóc vỏ',        'g',   99.000, 24.000,  0.300,  0.200, 0.9000, NULL::numeric(8,4), 260000.00),
        (12, 'Cà chua chín đỏ',           'g',   18.000,  0.900,  0.200,  3.900, 0.9500, NULL::numeric(8,4),  26000.00)
)
INSERT INTO "Ingredients" ("Id", "Name", "Unit")
SELECT md5('mt3y:ing:' || idx)::uuid, name, unit FROM ing_data;

-- IngredientVersions v1 (effective 2024-08-01 .. 2025-08-31)
WITH ing_data(idx, kcal, pro, fat, carb, edible, gml, price) AS (
    VALUES
        (1,  155.000, 12.600, 10.600,  1.100, 0.8900, NULL::numeric(8,4),  58000.00),
        (2,  143.000, 20.500,  6.500,  0.000, 0.9500, NULL::numeric(8,4), 135000.00),
        (3,  345.000,  6.800,  0.600, 77.200, 1.0000, NULL::numeric(8,4),  32000.00),
        (4,   16.000,  1.800,  0.200,  2.100, 0.8200, NULL::numeric(8,4),  28000.00),
        (5,  884.000,  0.000, 99.800,  0.000, 1.0000, 0.9200,              54000.00),
        (6,  208.000, 20.400, 13.400,  0.000, 0.9600, NULL::numeric(8,4), 320000.00),
        (7,   76.000,  8.100,  4.800,  1.900, 1.0000, NULL::numeric(8,4),  24000.00),
        (8,   61.000,  3.200,  3.300,  4.800, 1.0000, 1.0300,              36000.00),
        (9,   41.000,  0.900,  0.200,  9.600, 0.8500, NULL::numeric(8,4),  25000.00),
        (10,  26.000,  1.000,  0.100,  6.500, 0.8000, NULL::numeric(8,4),  22000.00),
        (11,  99.000, 24.000,  0.300,  0.200, 0.9000, NULL::numeric(8,4), 260000.00),
        (12,  18.000,  0.900,  0.200,  3.900, 0.9500, NULL::numeric(8,4),  26000.00)
)
INSERT INTO "IngredientVersions" (
    "Id", "IngredientId", "Version", "EnergyKcalPer100G", "ProteinGPer100G",
    "FatGPer100G", "CarbGPer100G", "PricePerKg", "EdibleFraction", "GramsPerMl",
    "EffectiveFrom", "EffectiveTo", "RecordedAt", "RecordedByUserId", "Source", "SourceRef", "SupersedesId"
)
SELECT
    md5('mt3y:ingv1:' || idx)::uuid,
    md5('mt3y:ing:' || idx)::uuid,
    1, kcal, pro, fat, carb, price, edible, gml,
    TIMESTAMPTZ '2024-08-01 00:00:00+00',
    TIMESTAMPTZ '2025-08-31 16:59:59+00',
    TIMESTAMPTZ '2024-08-01 01:00:00+00',
    md5('mt3y:user:kitchen')::uuid,
    'SYNTHETIC-REHEARSAL', 'SYNTHETIC-3Y-VDD-V1', NULL
FROM ing_data;

-- IngredientVersions v2 (effective 2025-09-01 .. open, supersedes v1)
WITH ing_data(idx, kcal, pro, fat, carb, edible, gml, price) AS (
    VALUES
        (1,  156.000, 12.700, 10.600,  1.100, 0.8900, NULL::numeric(8,4),  60000.00),
        (2,  145.000, 20.600,  6.600,  0.000, 0.9500, NULL::numeric(8,4), 140000.00),
        (3,  346.000,  6.900,  0.600, 77.300, 1.0000, NULL::numeric(8,4),  33000.00),
        (4,   17.000,  1.800,  0.200,  2.200, 0.8200, NULL::numeric(8,4),  29000.00),
        (5,  884.000,  0.000, 99.800,  0.000, 1.0000, 0.9200,              55000.00),
        (6,  209.000, 20.500, 13.500,  0.000, 0.9600, NULL::numeric(8,4), 325000.00),
        (7,   77.000,  8.200,  4.800,  1.900, 1.0000, NULL::numeric(8,4),  25000.00),
        (8,   62.000,  3.300,  3.300,  4.800, 1.0000, 1.0300,              37000.00),
        (9,   41.000,  0.900,  0.200,  9.600, 0.8500, NULL::numeric(8,4),  26000.00),
        (10,  27.000,  1.000,  0.100,  6.600, 0.8000, NULL::numeric(8,4),  23000.00),
        (11, 100.000, 24.100,  0.300,  0.200, 0.9000, NULL::numeric(8,4), 265000.00),
        (12,  19.000,  0.900,  0.200,  4.000, 0.9500, NULL::numeric(8,4),  27000.00)
)
INSERT INTO "IngredientVersions" (
    "Id", "IngredientId", "Version", "EnergyKcalPer100G", "ProteinGPer100G",
    "FatGPer100G", "CarbGPer100G", "PricePerKg", "EdibleFraction", "GramsPerMl",
    "EffectiveFrom", "EffectiveTo", "RecordedAt", "RecordedByUserId", "Source", "SourceRef", "SupersedesId"
)
SELECT
    md5('mt3y:ingv2:' || idx)::uuid,
    md5('mt3y:ing:' || idx)::uuid,
    2, kcal, pro, fat, carb, price, edible, gml,
    TIMESTAMPTZ '2025-09-01 00:00:00+00',
    NULL,
    TIMESTAMPTZ '2025-08-20 01:00:00+00',
    md5('mt3y:user:kitchen')::uuid,
    'SYNTHETIC-REHEARSAL', 'SYNTHETIC-3Y-VDD-V2',
    md5('mt3y:ingv1:' || idx)::uuid
FROM ing_data;

-- 8. Recipes (8 Vietnamese dishes) + RecipeVersions + RecipeIngredients
WITH rec_data(idx, name) AS (
    VALUES
        (1, 'Trứng chiên hành lá'),
        (2, 'Thịt kho trứng cút'),
        (3, 'Cơm trắng gạo thơm ST25'),
        (4, 'Canh cải ngọt thịt bằm'),
        (5, 'Cá hồi áp chảo sốt cam'),
        (6, 'Cháo tôm bí đỏ dinh dưỡng'),
        (7, 'Đậu phụ non sốt cà chua'),
        (8, 'Sữa tươi tiệt trùng bữa phụ')
)
INSERT INTO "Recipes" ("Id", "Name")
SELECT md5('mt3y:rec:' || idx)::uuid, name FROM rec_data;

INSERT INTO "RecipeVersions" (
    "Id", "RecipeId", "Version", "RecordedAt", "Reason", "RecordedByUserId",
    "RoundingKcalDecimals", "RoundingMacroDecimals", "ServingBasis"
)
SELECT
    md5('mt3y:recv1:' || idx)::uuid,
    md5('mt3y:rec:' || idx)::uuid,
    1, TIMESTAMPTZ '2024-08-15 02:00:00+00', 'Công thức chuẩn thử nghiệm',
    md5('mt3y:user:kitchen')::uuid, 0, 1, 30
FROM generate_series(1, 8) idx;

WITH ri(r_idx, i_idx, grams, qty, unit, basis) AS (
    VALUES
        (1, 1, 50.000, 1500.000, 'g',  'gross'),
        (1, 5,  5.000,  150.000, 'ml', 'edible'),
        (2, 2, 60.000, 1800.000, 'g',  'gross'),
        (2, 1, 30.000,  900.000, 'g',  'gross'),
        (3, 3, 70.000, 2100.000, 'g',  'edible'),
        (4, 4, 50.000, 1500.000, 'g',  'gross'),
        (4, 2, 25.000,  750.000, 'g',  'gross'),
        (5, 6, 55.000, 1650.000, 'g',  'gross'),
        (5, 5,  5.000,  150.000, 'ml', 'edible'),
        (6, 11,40.000, 1200.000, 'g',  'gross'),
        (6, 10,60.000, 1800.000, 'g',  'gross'),
        (7, 7, 60.000, 1800.000, 'g',  'edible'),
        (7, 12,40.000, 1200.000, 'g',  'gross'),
        (8, 8,180.000, 5400.000, 'ml', 'edible')
)
INSERT INTO "RecipeIngredients" ("Id", "RecipeVersionId", "IngredientVersionId", "GramsPerPortion", "Quantity", "Unit", "WeightBasis")
SELECT
    md5('mt3y:ri:' || r_idx || ':' || i_idx)::uuid,
    md5('mt3y:recv1:' || r_idx)::uuid,
    md5('mt3y:ingv2:' || i_idx)::uuid,
    grams, qty, unit, basis
FROM ri;

-- 9. Suppliers (6 Vietnamese suppliers) + 12 SupplierRevisions (v1 + v2, with non-null synthetic Contact for redaction check)
WITH sup(idx, name1, name2, contact, ref) AS (
    VALUES
        (1, 'Hợp tác xã Nông sản Xanh Đà Lạt',         'HTX Nông sản Hữu cơ Đà Lạt',           'secret-ncc01@rehearsal.local / 0909-111-001', 'NCC-DL-01'),
        (2, 'Công ty TNHH Thực phẩm Sạch Đồng Nai',    'Công ty Thực phẩm An toàn Đồng Nai',   'secret-ncc02@rehearsal.local / 0909-111-002', 'NCC-DN-02'),
        (3, 'Trang trại Trứng Gia cầm Bình Dương',     'Trang trại Trứng Sạch Bình Dương',     'secret-ncc03@rehearsal.local / 0909-111-003', 'NCC-BD-03'),
        (4, 'Công ty Cổ phần Thủy sản Miền Tây',       'CTCP Thủy sản Tươi sống Miền Tây',     'secret-ncc04@rehearsal.local / 0909-111-004', 'NCC-MT-04'),
        (5, 'Nhà máy Sữa Dinh dưỡng Sài Gòn',          'Nhà máy Sữa Tươi Dinh dưỡng Sài Gòn',  'secret-ncc05@rehearsal.local / 0909-111-005', 'NCC-SG-05'),
        (6, 'Cơ sở Gạo Đặc sản Sóc Trăng',             'Cơ sở Gạo Thơm Đặc sản Sóc Trăng',     'secret-ncc06@rehearsal.local / 0909-111-006', 'NCC-ST-06')
)
INSERT INTO "Suppliers" ("Id", "CreatedAt", "CreatedByUserId")
SELECT md5('mt3y:sup:' || idx)::uuid, TIMESTAMPTZ '2024-08-01 01:00:00+00', md5('mt3y:user:kitchen')::uuid FROM sup;

WITH sup(idx, name1, name2, contact, ref) AS (
    VALUES
        (1, 'Hợp tác xã Nông sản Xanh Đà Lạt',         'HTX Nông sản Hữu cơ Đà Lạt',           'secret-ncc01@rehearsal.local / 0909-111-001', 'NCC-DL-01'),
        (2, 'Công ty TNHH Thực phẩm Sạch Đồng Nai',    'Công ty Thực phẩm An toàn Đồng Nai',   'secret-ncc02@rehearsal.local / 0909-111-002', 'NCC-DN-02'),
        (3, 'Trang trại Trứng Gia cầm Bình Dương',     'Trang trại Trứng Sạch Bình Dương',     'secret-ncc03@rehearsal.local / 0909-111-003', 'NCC-BD-03'),
        (4, 'Công ty Cổ phần Thủy sản Miền Tây',       'CTCP Thủy sản Tươi sống Miền Tây',     'secret-ncc04@rehearsal.local / 0909-111-004', 'NCC-MT-04'),
        (5, 'Nhà máy Sữa Dinh dưỡng Sài Gòn',          'Nhà máy Sữa Tươi Dinh dưỡng Sài Gòn',  'secret-ncc05@rehearsal.local / 0909-111-005', 'NCC-SG-05'),
        (6, 'Cơ sở Gạo Đặc sản Sóc Trăng',             'Cơ sở Gạo Thơm Đặc sản Sóc Trăng',     'secret-ncc06@rehearsal.local / 0909-111-006', 'NCC-ST-06')
)
INSERT INTO "SupplierRevisions" (
    "Id", "SupplierId", "Version", "Name", "Contact", "Reference", "Reason", "PriorVersionId", "RecordedAt", "RecordedByUserId"
)
SELECT md5('mt3y:supv1:' || idx)::uuid, md5('mt3y:sup:' || idx)::uuid, 1, name1, contact, ref,
       'Khởi tạo nhà cung cấp thử nghiệm', NULL, TIMESTAMPTZ '2024-08-01 01:00:00+00', md5('mt3y:user:kitchen')::uuid
FROM sup
UNION ALL
SELECT md5('mt3y:supv2:' || idx)::uuid, md5('mt3y:sup:' || idx)::uuid, 2, name2, contact, ref || '-V2',
       'Cập nhật tên pháp lý năm học mới', md5('mt3y:supv1:' || idx)::uuid, TIMESTAMPTZ '2025-08-15 01:00:00+00', md5('mt3y:user:kitchen')::uuid
FROM sup;

-- 10. School Days (200 weekdays/year x 3 years = 600 school days) x 3 MealTypes = 1,800 MealDays
CREATE TEMP TABLE tmp_school_days (
    day_seq int PRIMARY KEY,
    y_idx int NOT NULL,
    school_year text NOT NULL,
    meal_date date NOT NULL,
    month_bucket int NOT NULL
);

WITH raw_days AS (
    SELECT 1 AS y_idx, '2024-2025' AS school_year, d::date AS meal_date,
           row_number() OVER (ORDER BY d) AS rn
    FROM generate_series(DATE '2024-09-02', DATE '2025-06-30', INTERVAL '1 day') d
    WHERE extract(isodow FROM d) <= 5
    UNION ALL
    SELECT 2, '2025-2026', d::date, row_number() OVER (ORDER BY d)
    FROM generate_series(DATE '2025-09-01', DATE '2026-06-30', INTERVAL '1 day') d
    WHERE extract(isodow FROM d) <= 5
    UNION ALL
    SELECT 3, '2026-2027', d::date, row_number() OVER (ORDER BY d)
    FROM generate_series(DATE '2026-09-01', DATE '2027-06-30', INTERVAL '1 day') d
    WHERE extract(isodow FROM d) <= 5
)
INSERT INTO tmp_school_days (day_seq, y_idx, school_year, meal_date, month_bucket)
SELECT
    row_number() OVER (ORDER BY meal_date),
    y_idx,
    school_year,
    meal_date,
    ((extract(year FROM meal_date)::int - 2024) * 12) + extract(month FROM meal_date)::int
FROM raw_days
WHERE rn <= 200;

INSERT INTO "MealDays" (
    "Id", "Date", "MealType", "CutoffAt", "PublishedAt", "SchoolYear",
    "SettledAt", "DecisionRevision", "CancellationReason", "IsCancelled"
)
SELECT
    md5('mt3y:md:' || d.day_seq || ':' || mt.meal_type)::uuid,
    d.meal_date,
    mt.meal_type,
    CASE WHEN mt.meal_type = 'Breakfast'
         THEN ((d.meal_date - 1)::timestamp + TIME '21:00:00') AT TIME ZONE 'Asia/Ho_Chi_Minh'
         ELSE (d.meal_date::timestamp + TIME '07:00:00') AT TIME ZONE 'Asia/Ho_Chi_Minh'
    END,
    ((d.meal_date - 2)::timestamp + TIME '10:00:00') AT TIME ZONE 'Asia/Ho_Chi_Minh',
    d.school_year,
    CASE WHEN mt.meal_type = 'Breakfast'
         THEN ((d.meal_date - 1)::timestamp + TIME '21:01:00') AT TIME ZONE 'Asia/Ho_Chi_Minh'
         ELSE (d.meal_date::timestamp + TIME '07:01:00') AT TIME ZONE 'Asia/Ho_Chi_Minh'
    END,
    1,
    NULL,
    FALSE
FROM tmp_school_days d
CROSS JOIN (VALUES ('Breakfast'), ('Lunch'), ('Snack')) AS mt(meal_type);

-- 11. IngredientSourceEntries (30 months x 12 ingredients x 2 suppliers = 720? Let's do 3 receipts/month x 12 ing x 30 months = 1,080; or 2 receipts per month_bucket x 12 ingredients = ~720 entries + v2 corrections)
-- Even better: for every distinct month_bucket (30 months across 3 years) x 12 ingredients x 2 receipts (Receipt A + Receipt B) = 720 entries, plus 180 v2 corrections!
-- ReferenceDate = first day of that month (always <= every meal_date in that month!).
WITH buckets AS (
    SELECT DISTINCT month_bucket, date_trunc('month', meal_date)::date AS ref_date, y_idx
    FROM tmp_school_days
),
slots(slot) AS (VALUES (1), (2)),
ings AS (SELECT generate_series(1, 12) AS ing_idx)
INSERT INTO "IngredientSourceEntries" ("Id", "IngredientId", "CreatedAt", "CreatedByUserId")
SELECT
    md5('mt3y:se:' || b.month_bucket || ':' || i.ing_idx || ':' || s.slot)::uuid,
    md5('mt3y:ing:' || i.ing_idx)::uuid,
    (b.ref_date::timestamp + TIME '06:00:00') AT TIME ZONE 'Asia/Ho_Chi_Minh',
    md5('mt3y:user:kitchen')::uuid
FROM buckets b CROSS JOIN ings i CROSS JOIN slots s;

WITH buckets AS (
    SELECT DISTINCT month_bucket, date_trunc('month', meal_date)::date AS ref_date, y_idx
    FROM tmp_school_days
),
slots(slot) AS (VALUES (1), (2)),
ing_units(ing_idx, unit) AS (
    VALUES (1,'g'),(2,'g'),(3,'g'),(4,'g'),(5,'ml'),(6,'g'),(7,'g'),(8,'ml'),(9,'g'),(10,'g'),(11,'g'),(12,'g')
)
INSERT INTO "IngredientSourceEntryVersions" (
    "Id", "SourceEntryId", "Version", "SupplierRevisionId", "ReferenceDate",
    "Quantity", "Unit", "DeliveryRef", "LotRef", "Reason", "PriorVersionId", "RecordedAt", "RecordedByUserId"
)
SELECT
    md5('mt3y:sev1:' || b.month_bucket || ':' || i.ing_idx || ':' || s.slot)::uuid,
    md5('mt3y:se:' || b.month_bucket || ':' || i.ing_idx || ':' || s.slot)::uuid,
    1,
    CASE WHEN b.y_idx = 1
         THEN md5('mt3y:supv1:' || (((i.ing_idx + s.slot - 2) % 6) + 1))::uuid
         ELSE md5('mt3y:supv2:' || (((i.ing_idx + s.slot - 2) % 6) + 1))::uuid
    END,
    b.ref_date,
    50000.000,
    i.unit,
    'PNK-' || to_char(b.ref_date, 'YYYYMM') || '-' || lpad(i.ing_idx::text, 2, '0') || '-' || s.slot,
    'LO-' || to_char(b.ref_date, 'YYMM') || '-' || i.ing_idx || s.slot,
    'Phiếu nhập kho định kỳ',
    NULL,
    (b.ref_date::timestamp + TIME '06:05:00') AT TIME ZONE 'Asia/Ho_Chi_Minh',
    md5('mt3y:user:kitchen')::uuid
FROM buckets b CROSS JOIN ing_units i CROSS JOIN slots s;

-- Add v2 source entry corrections for slot 1 on odd months (keeps realistic version history)
WITH buckets AS (
    SELECT DISTINCT month_bucket, date_trunc('month', meal_date)::date AS ref_date, y_idx
    FROM tmp_school_days
    WHERE month_bucket % 2 = 1
),
ing_units(ing_idx, unit) AS (
    VALUES (1,'g'),(2,'g'),(3,'g'),(4,'g'),(5,'ml'),(6,'g'),(7,'g'),(8,'ml'),(9,'g'),(10,'g'),(11,'g'),(12,'g')
)
INSERT INTO "IngredientSourceEntryVersions" (
    "Id", "SourceEntryId", "Version", "SupplierRevisionId", "ReferenceDate",
    "Quantity", "Unit", "DeliveryRef", "LotRef", "Reason", "PriorVersionId", "RecordedAt", "RecordedByUserId"
)
SELECT
    md5('mt3y:sev2:' || b.month_bucket || ':' || i.ing_idx || ':1')::uuid,
    md5('mt3y:se:' || b.month_bucket || ':' || i.ing_idx || ':1')::uuid,
    2,
    CASE WHEN b.y_idx = 1
         THEN md5('mt3y:supv1:' || (((i.ing_idx - 1) % 6) + 1))::uuid
         ELSE md5('mt3y:supv2:' || (((i.ing_idx - 1) % 6) + 1))::uuid
    END,
    b.ref_date,
    52000.000,
    i.unit,
    'PNK-' || to_char(b.ref_date, 'YYYYMM') || '-' || lpad(i.ing_idx::text, 2, '0') || '-1-V2',
    'LO-' || to_char(b.ref_date, 'YYMM') || '-' || i.ing_idx || '1B',
    'Điều chỉnh số phiếu giao nhận thực tế',
    md5('mt3y:sev1:' || b.month_bucket || ':' || i.ing_idx || ':1')::uuid,
    (b.ref_date::timestamp + TIME '06:30:00') AT TIME ZONE 'Asia/Ho_Chi_Minh',
    md5('mt3y:user:kitchen')::uuid
FROM buckets b CROSS JOIN ing_units i;

-- 12. Menus, MenuVersions, MenuItems, MenuTransitions (1,800 published menus)
INSERT INTO "Menus" ("Id", "MealDayId", "CreatedAt", "CreatedByUserId")
SELECT
    md5('mt3y:menu:' || md."Id"::text)::uuid,
    md."Id",
    md."PublishedAt" - INTERVAL '2 hours',
    md5('mt3y:user:kitchen')::uuid
FROM "MealDays" md;

INSERT INTO "MenuVersions" ("Id", "MenuId", "Version", "Reason", "PriorVersionId", "RecordedAt", "RecordedByUserId")
SELECT
    md5('mt3y:mv1:' || md."Id"::text)::uuid,
    md5('mt3y:menu:' || md."Id"::text)::uuid,
    1, 'Thực đơn chuẩn theo ngày', NULL,
    md."PublishedAt" - INTERVAL '2 hours',
    md5('mt3y:user:kitchen')::uuid
FROM "MealDays" md;

INSERT INTO "MenuItems" ("Id", "MenuVersionId", "RecipeVersionId", "PlannedPortions", "SortOrder")
SELECT
    md5('mt3y:mi:' || md."Id"::text || ':' || slot)::uuid,
    md5('mt3y:mv1:' || md."Id"::text)::uuid,
    CASE
        WHEN md."MealType" = 'Breakfast' AND slot = 1 THEN md5('mt3y:recv1:6')::uuid
        WHEN md."MealType" = 'Breakfast' AND slot = 2 THEN md5('mt3y:recv1:8')::uuid
        WHEN md."MealType" = 'Lunch'     AND slot = 1 THEN md5('mt3y:recv1:1')::uuid
        WHEN md."MealType" = 'Lunch'     AND slot = 2 THEN md5('mt3y:recv1:4')::uuid
        WHEN md."MealType" = 'Snack'     AND slot = 1 THEN md5('mt3y:recv1:7')::uuid
        ELSE md5('mt3y:recv1:8')::uuid
    END,
    300,
    slot
FROM "MealDays" md
CROSS JOIN (VALUES (1), (2)) AS s(slot);

INSERT INTO "MenuTransitions" ("Id", "MenuVersionId", "Sequence", "State", "Reason", "ActorUserId", "At")
SELECT md5('mt3y:mt:' || md."Id"::text || ':1')::uuid, md5('mt3y:mv1:' || md."Id"::text)::uuid,
       1, 'draft', 'Khởi tạo thực đơn', md5('mt3y:user:kitchen')::uuid, md."PublishedAt" - INTERVAL '2 hours'
FROM "MealDays" md
UNION ALL
SELECT md5('mt3y:mt:' || md."Id"::text || ':2')::uuid, md5('mt3y:mv1:' || md."Id"::text)::uuid,
       2, 'published', 'Ban giám hiệu phê duyệt', md5('mt3y:user:admin')::uuid, md."PublishedAt"
FROM "MealDays" md;

-- 13. PortionSettlements (18,000 v1 + 1,800 v2 amended = 19,800 rows)
INSERT INTO "PortionSettlements" (
    "Id", "MealDayId", "Count", "SettledAt", "SettledBy", "Reason",
    "SupersedesId", "ClassId", "ClassName", "CutoffAt", "Version", "KitchenAdjustment"
)
SELECT
    md5('mt3y:ps1:' || md."Id"::text || ':' || c."Id"::text)::uuid,
    md."Id",
    28 + ((d.day_seq + ascii(substring(c."Name", 5, 1))) % 3),
    md."SettledAt",
    'system',
    NULL,
    NULL,
    c."Id",
    c."Name",
    md."CutoffAt",
    1,
    0
FROM "MealDays" md
JOIN tmp_school_days d ON d.meal_date = md."Date"
JOIN "Classes" c ON c."SchoolYear" = md."SchoolYear";

-- v2 amended settlements for 10% of class-meals (Class 1 every 1st day of 10 -> 1,800 rows)
INSERT INTO "PortionSettlements" (
    "Id", "MealDayId", "Count", "SettledAt", "SettledBy", "Reason",
    "SupersedesId", "ClassId", "ClassName", "CutoffAt", "Version", "KitchenAdjustment"
)
SELECT
    md5('mt3y:ps2:' || md."Id"::text || ':' || c."Id"::text)::uuid,
    md."Id",
    29,
    md."SettledAt" + INTERVAL '15 minutes',
    'admin.a@rehearsal.mealtrace.local',
    'Điều chỉnh suất ăn sau giờ chốt (bổ sung trẻ đi học muộn)',
    md5('mt3y:ps1:' || md."Id"::text || ':' || c."Id"::text)::uuid,
    c."Id",
    c."Name",
    md."CutoffAt",
    2,
    1
FROM "MealDays" md
JOIN tmp_school_days d ON d.meal_date = md."Date"
JOIN "Classes" c ON c."SchoolYear" = md."SchoolYear" AND c."Name" = 'Lớp Mầm 1';

-- SettlementAcknowledgements (1,800 rows)
INSERT INTO "SettlementAcknowledgements" (
    "Id", "MealDayId", "AcknowledgedAt", "AcknowledgedBy", "AcknowledgedByName", "PortionsCount", "Note", "SnapshotToken"
)
SELECT
    md5('mt3y:ack:' || md."Id"::text)::uuid,
    md."Id",
    md."SettledAt" + INTERVAL '20 minutes',
    md5('mt3y:user:kitchen')::text,
    'Nhân viên Bếp Thử nghiệm K',
    290,
    'Bếp đã xác nhận tổng suất ăn',
    md5('mt3y:tok:' || md."Id"::text) || md5('mt3y:tok2:' || md."Id"::text)
FROM "MealDays" md;

-- Audit/History: MealAbsences (1,800 rows), MealRegistrations (1,800 rows), MealCalendarAudits (60 rows), PortionAmendments (600 rows) + Resolutions (600 rows)
INSERT INTO "MealAbsences" ("Id", "StudentId", "ReportedByUserId", "FromDate", "ToDate", "Reason", "ReportedAt", "CancelledAt", "SchoolYear")
SELECT
    md5('mt3y:abs:' || d.day_seq || ':' || k)::uuid,
    md5('mt3y:student:' || (((d.day_seq * 3 + k) % 200) + 1))::uuid,
    md5('mt3y:user:parent_a')::uuid,
    d.meal_date,
    d.meal_date,
    'Trẻ nghỉ phép gia đình (dữ liệu tổng hợp)',
    ((d.meal_date - 1)::timestamp + TIME '18:00:00') AT TIME ZONE 'Asia/Ho_Chi_Minh',
    NULL,
    d.school_year
FROM tmp_school_days d
CROSS JOIN generate_series(1, 3) k;

INSERT INTO "MealRegistrations" (
    "Id", "MealDayId", "StudentId", "WillEat", "RecordedAt", "Reason",
    "SupersedesId", "RecordedByName", "RecordedByUserId", "Sequence"
)
SELECT
    md5('mt3y:mreg:' || md."Id"::text)::uuid,
    md."Id",
    md5('mt3y:student:1')::uuid,
    TRUE,
    md."CutoffAt" - INTERVAL '30 minutes',
    'Xác nhận ăn bán trú trước giờ chốt',
    NULL,
    'Giáo viên Lớp Mầm 1',
    md5('mt3y:user:teacher')::uuid,
    1
FROM "MealDays" md;

INSERT INTO "MealCalendarAudits" (
    "Id", "ActorName", "SchoolYear", "Date", "Kind", "BeforeJson", "AfterJson", "Reason", "ActorId", "RecordedAt"
)
SELECT
    md5('mt3y:calaud:' || n)::uuid,
    'Quản trị viên Thử nghiệm A',
    CASE WHEN n <= 20 THEN '2024-2025' WHEN n <= 40 THEN '2025-2026' ELSE '2026-2027' END,
    NULL,
    'ScheduleUpdated',
    '{"weekdays":[1,2,3,4,5]}',
    '{"weekdays":[1,2,3,4,5]}',
    'Cập nhật lịch vận hành bếp thử nghiệm #' || n,
    md5('mt3y:user:admin')::uuid,
    TIMESTAMPTZ '2024-09-01 02:00:00+00' + (n * INTERVAL '15 days')
FROM generate_series(1, 60) n;

INSERT INTO "PortionAmendments" (
    "Id", "BaseSettlementId", "StudentId", "StudentName", "StudentCode", "EnrollmentId",
    "WasEating", "WillEat", "Reason", "RequestedBy", "RequestedByName", "RequestedAt", "IsQuantityOnly", "Quantity"
)
SELECT
    md5('mt3y:pa:' || md."Id"::text)::uuid,
    md5('mt3y:ps1:' || md."Id"::text || ':' || c."Id"::text)::uuid,
    md5('mt3y:student:1')::uuid,
    'Trần Minh An 001',
    'MT3Y-0001',
    NULL,
    FALSE, TRUE,
    'Bổ sung suất ăn sau giờ chốt',
    md5('mt3y:user:teacher')::uuid,
    'Giáo viên Lớp Mầm 1',
    md."SettledAt" + INTERVAL '5 minutes',
    FALSE, 1
FROM "MealDays" md
JOIN "Classes" c ON c."SchoolYear" = md."SchoolYear" AND c."Name" = 'Lớp Mầm 1'
WHERE md."MealType" = 'Lunch';

INSERT INTO "PortionAmendmentResolutions" (
    "AmendmentId", "Approved", "AppliedSettlementId", "Reason", "ReviewedBy", "ReviewedByName", "ReviewedAt"
)
SELECT
    md5('mt3y:pa:' || md."Id"::text)::uuid,
    TRUE,
    md5('mt3y:ps2:' || md."Id"::text || ':' || c."Id"::text)::uuid,
    'Đã duyệt bổ sung suất ăn',
    md5('mt3y:user:admin')::uuid,
    'Quản trị viên Thử nghiệm A',
    md."SettledAt" + INTERVAL '15 minutes'
FROM "MealDays" md
JOIN "Classes" c ON c."SchoolYear" = md."SchoolYear" AND c."Name" = 'Lớp Mầm 1'
WHERE md."MealType" = 'Lunch';

-- 14. Servings (18,000), ServingVersions (18,000 v1 + 900 v2 = 18,900), ServedDishes (37,800), IngredientUses (75,600), SourceAllocations (151,200)
INSERT INTO "Servings" ("Id", "MealDayId", "ClassId", "CreatedAt")
SELECT
    md5('mt3y:srv:' || md."Id"::text || ':' || c."Id"::text)::uuid,
    md."Id",
    c."Id",
    md."SettledAt" + INTERVAL '3 hours'
FROM "MealDays" md
JOIN "Classes" c ON c."SchoolYear" = md."SchoolYear";

-- ServingVersions v1 (18,000 rows)
INSERT INTO "ServingVersions" (
    "Id", "ServingId", "Version", "PriorVersionId", "MenuVersionId", "SettlementId",
    "SnapshotToken", "RecordedAt", "ResponsibleStaffId", "CorrectionReason", "ClientRequestId", "RequestPayloadHash"
)
SELECT
    md5('mt3y:sv1:' || md."Id"::text || ':' || c."Id"::text)::uuid,
    md5('mt3y:srv:' || md."Id"::text || ':' || c."Id"::text)::uuid,
    1,
    NULL,
    md5('mt3y:mv1:' || md."Id"::text)::uuid,
    CASE WHEN c."Name" = 'Lớp Mầm 1'
         THEN md5('mt3y:ps2:' || md."Id"::text || ':' || c."Id"::text)::uuid
         ELSE md5('mt3y:ps1:' || md."Id"::text || ':' || c."Id"::text)::uuid
    END,
    md5('mt3y:svtok:' || md."Id"::text || ':' || c."Id"::text) || md5('mt3y:svtok2:' || md."Id"::text || ':' || c."Id"::text),
    md."SettledAt" + INTERVAL '3 hours',
    md5('mt3y:user:kitchen')::text,
    NULL,
    md5('mt3y:svreq1:' || md."Id"::text || ':' || c."Id"::text)::uuid,
    md5('mt3y:svhash1:' || md."Id"::text || ':' || c."Id"::text) || md5('mt3y:svhash1b:' || md."Id"::text || ':' || c."Id"::text)
FROM "MealDays" md
JOIN "Classes" c ON c."SchoolYear" = md."SchoolYear";

-- ServingVersions v2 corrections (900 rows: every even day_seq for Lớp Mầm 1 across all 3 meal types)
INSERT INTO "ServingVersions" (
    "Id", "ServingId", "Version", "PriorVersionId", "MenuVersionId", "SettlementId",
    "SnapshotToken", "RecordedAt", "ResponsibleStaffId", "CorrectionReason", "ClientRequestId", "RequestPayloadHash"
)
SELECT
    md5('mt3y:sv2:' || md."Id"::text || ':' || c."Id"::text)::uuid,
    md5('mt3y:srv:' || md."Id"::text || ':' || c."Id"::text)::uuid,
    2,
    md5('mt3y:sv1:' || md."Id"::text || ':' || c."Id"::text)::uuid,
    md5('mt3y:mv1:' || md."Id"::text)::uuid,
    md5('mt3y:ps2:' || md."Id"::text || ':' || c."Id"::text)::uuid,
    md5('mt3y:svtok:' || md."Id"::text || ':' || c."Id"::text) || md5('mt3y:svtok2:' || md."Id"::text || ':' || c."Id"::text),
    md."SettledAt" + INTERVAL '3 hours 30 minutes',
    md5('mt3y:user:kitchen')::text,
    'Điều chỉnh định lượng nguyên liệu thực tế sau chia suất',
    md5('mt3y:svreq2:' || md."Id"::text || ':' || c."Id"::text)::uuid,
    md5('mt3y:svhash2:' || md."Id"::text || ':' || c."Id"::text) || md5('mt3y:svhash2b:' || md."Id"::text || ':' || c."Id"::text)
FROM "MealDays" md
JOIN tmp_school_days d ON d.meal_date = md."Date"
JOIN "Classes" c ON c."SchoolYear" = md."SchoolYear" AND c."Name" = 'Lớp Mầm 1'
WHERE d.day_seq % 2 = 0;

-- ServedDishes (2 dishes per ServingVersion = 37,800 rows)
INSERT INTO "ServedDishes" (
    "Id", "ServingVersionId", "PlannedRecipeVersionId", "ActualRecipeVersionId", "ServedPortions", "SubstitutionReason"
)
SELECT
    md5('mt3y:sd:' || sv."Id"::text || ':' || slot)::uuid,
    sv."Id",
    CASE
        WHEN md."MealType" = 'Breakfast' AND slot = 1 THEN md5('mt3y:recv1:6')::uuid
        WHEN md."MealType" = 'Breakfast' AND slot = 2 THEN md5('mt3y:recv1:8')::uuid
        WHEN md."MealType" = 'Lunch'     AND slot = 1 THEN md5('mt3y:recv1:1')::uuid
        WHEN md."MealType" = 'Lunch'     AND slot = 2 THEN md5('mt3y:recv1:4')::uuid
        WHEN md."MealType" = 'Snack'     AND slot = 1 THEN md5('mt3y:recv1:7')::uuid
        ELSE md5('mt3y:recv1:8')::uuid
    END,
    CASE
        WHEN md."MealType" = 'Lunch' AND slot = 1 AND sv."Version" = 2 THEN md5('mt3y:recv1:2')::uuid
        WHEN md."MealType" = 'Breakfast' AND slot = 1 THEN md5('mt3y:recv1:6')::uuid
        WHEN md."MealType" = 'Breakfast' AND slot = 2 THEN md5('mt3y:recv1:8')::uuid
        WHEN md."MealType" = 'Lunch'     AND slot = 1 THEN md5('mt3y:recv1:1')::uuid
        WHEN md."MealType" = 'Lunch'     AND slot = 2 THEN md5('mt3y:recv1:4')::uuid
        WHEN md."MealType" = 'Snack'     AND slot = 1 THEN md5('mt3y:recv1:7')::uuid
        ELSE md5('mt3y:recv1:8')::uuid
    END,
    29,
    CASE WHEN md."MealType" = 'Lunch' AND slot = 1 AND sv."Version" = 2
         THEN 'Thay đổi món tương đương dinh dưỡng do nguyên liệu giao muộn'
         ELSE NULL
    END
FROM "ServingVersions" sv
JOIN "Servings" s ON s."Id" = sv."ServingId"
JOIN "MealDays" md ON md."Id" = s."MealDayId"
CROSS JOIN (VALUES (1), (2)) AS sl(slot);

-- IngredientUses (2 uses per ServedDish = 75,600 rows; pinned to effective IngredientVersion for that year!)
WITH dish_ing(meal_type, slot, u_slot, ing_idx, qty, unit, basis) AS (
    VALUES
        ('Breakfast', 1, 1, 11, 1000.0000, 'g',  'gross'),
        ('Breakfast', 1, 2, 10, 1500.0000, 'g',  'gross'),
        ('Breakfast', 2, 1,  8, 5000.0000, 'ml', 'edible'),
        ('Breakfast', 2, 2,  3, 1500.0000, 'g',  'edible'),
        ('Lunch',     1, 1,  1, 1000.0000, 'g',  'gross'),
        ('Lunch',     1, 2,  5,  150.0000, 'ml', 'edible'),
        ('Lunch',     2, 1,  4, 1200.0000, 'g',  'gross'),
        ('Lunch',     2, 2,  2, 1000.0000, 'g',  'gross'),
        ('Snack',     1, 1,  7, 1500.0000, 'g',  'edible'),
        ('Snack',     1, 2, 12,  800.0000, 'g',  'gross'),
        ('Snack',     2, 1,  8, 4500.0000, 'ml', 'edible'),
        ('Snack',     2, 2,  9,  900.0000, 'g',  'gross')
),
dish_slots AS (
    SELECT
        sd."Id" AS dish_id,
        md."MealType" AS meal_type,
        d.y_idx,
        d.month_bucket,
        CASE WHEN sd."Id" = md5('mt3y:sd:' || sd."ServingVersionId"::text || ':1')::uuid THEN 1 ELSE 2 END AS slot
    FROM "ServedDishes" sd
    JOIN "ServingVersions" sv ON sv."Id" = sd."ServingVersionId"
    JOIN "Servings" s ON s."Id" = sv."ServingId"
    JOIN "MealDays" md ON md."Id" = s."MealDayId"
    JOIN tmp_school_days d ON d.meal_date = md."Date"
)
INSERT INTO "IngredientUses" (
    "Id", "ServedDishId", "IngredientId", "NutrientVersionId",
    "Quantity", "Unit", "WeightBasis", "MissingQuantity", "MissingReason"
)
SELECT
    md5('mt3y:iu:' || ds.dish_id::text || ':' || di.u_slot)::uuid,
    ds.dish_id,
    md5('mt3y:ing:' || di.ing_idx)::uuid,
    CASE WHEN ds.y_idx = 1
         THEN md5('mt3y:ingv1:' || di.ing_idx)::uuid
         ELSE md5('mt3y:ingv2:' || di.ing_idx)::uuid
    END,
    di.qty,
    di.unit,
    di.basis,
    NULL,
    NULL
FROM dish_slots ds
JOIN dish_ing di ON di.meal_type = ds.meal_type AND di.slot = ds.slot;

-- SourceAllocations (2 split receipts per IngredientUse: 60% slot 1 + 40% slot 2 = 151,200 rows; sums cleanly to Quantity!)
WITH use_ctx AS (
    SELECT
        iu."Id" AS use_id,
        iu."Quantity" AS qty,
        iu."Unit" AS unit,
        d.month_bucket,
        CASE iu."IngredientId"
            WHEN md5('mt3y:ing:1')::uuid  THEN 1
            WHEN md5('mt3y:ing:2')::uuid  THEN 2
            WHEN md5('mt3y:ing:3')::uuid  THEN 3
            WHEN md5('mt3y:ing:4')::uuid  THEN 4
            WHEN md5('mt3y:ing:5')::uuid  THEN 5
            WHEN md5('mt3y:ing:6')::uuid  THEN 6
            WHEN md5('mt3y:ing:7')::uuid  THEN 7
            WHEN md5('mt3y:ing:8')::uuid  THEN 8
            WHEN md5('mt3y:ing:9')::uuid  THEN 9
            WHEN md5('mt3y:ing:10')::uuid THEN 10
            WHEN md5('mt3y:ing:11')::uuid THEN 11
            ELSE 12
        END AS ing_idx
    FROM "IngredientUses" iu
    JOIN "ServedDishes" sd ON sd."Id" = iu."ServedDishId"
    JOIN "ServingVersions" sv ON sv."Id" = sd."ServingVersionId"
    JOIN "Servings" s ON s."Id" = sv."ServingId"
    JOIN "MealDays" md ON md."Id" = s."MealDayId"
    JOIN tmp_school_days d ON d.meal_date = md."Date"
)
INSERT INTO "SourceAllocations" ("Id", "IngredientUseId", "SourceEntryVersionId", "Quantity", "Unit")
SELECT
    md5('mt3y:sa:' || uc.use_id::text || ':1')::uuid,
    uc.use_id,
    CASE WHEN uc.month_bucket % 2 = 1
         THEN md5('mt3y:sev2:' || uc.month_bucket || ':' || uc.ing_idx || ':1')::uuid
         ELSE md5('mt3y:sev1:' || uc.month_bucket || ':' || uc.ing_idx || ':1')::uuid
    END,
    round(uc.qty * 0.60, 4),
    uc.unit
FROM use_ctx uc
UNION ALL
SELECT
    md5('mt3y:sa:' || uc.use_id::text || ':2')::uuid,
    uc.use_id,
    md5('mt3y:sev1:' || uc.month_bucket || ':' || uc.ing_idx || ':2')::uuid,
    uc.qty - round(uc.qty * 0.60, 4),
    uc.unit
FROM use_ctx uc;

COMMIT;

ANALYZE;
