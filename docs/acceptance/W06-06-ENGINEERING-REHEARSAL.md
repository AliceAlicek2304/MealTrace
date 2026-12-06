# MealTrace — W06-06 Three-Year Performance, Vietnamese PDF & Recovery Engineering Rehearsal

> [!IMPORTANT]
> **GOVERNANCE BOUNDARY — ENGINEERING REHEARSAL ONLY.**
> This document records an **isolated local engineering rehearsal** for `W06-06` executed against a disposable PostgreSQL 18.6 cluster and isolated `LocalPhotoStorage`.
> - **THIS IS NOT FORMAL BM04 ACCEPTANCE.**
> - **Formal BM04 status for `W06-06` remains `NOT_RUN`.**
> - The proposed **30-request / p95 NFR-06 measurement protocol** still requires formal reviewer sign-off before BM04 acceptance.
> - **Zero** commands, dumps, restores, or schema operations were executed against any shared Supabase, Dev, Staging, Production, or Golden database.

---

## 1. Baseline, Isolation & Environment

| Field | Value |
|---|---|
| Repository | `AliceAlicek2304/MealTrace` |
| Verified `origin/main` Baseline SHA | `1e19a2ad906f5b033dd0de44ed36a706d3359302` (`1e19a2a`, PR #29) |
| Rehearsal Branch | `test/w06-06-performance-recovery` |
| Isolated Worktree | `D:\Capstone\MealTrace-w06-06` (no edits to Report 5 or BE3 worktrees) |
| Executed At (UTC) | `2026-12-06T20:44:28Z` (rehearsal run) |
| OS | `Microsoft Windows 11 Pro 10.0.26100` |
| CPU | `AMD Ryzen 5 4600H with Radeon Graphics` (6 cores / 12 logical) |
| RAM | `15.37 GB` |
| .NET SDK / Build | `.NET 8.0.421` (`Release` build, `0` warnings, `0` errors) |
| PostgreSQL Engine | `PostgreSQL 18.6` (`C:\Program Files\PostgreSQL\18\bin`) |
| Database Isolation | Ephemeral local `initdb` cluster on `127.0.0.1:<random-port>`, stopped & removed on exit |
| EF Core Migration Chain | `31` migrations through `20261205152119_MonthlyReportConcurrencyAndTriggerHardening` |
| Reproducible Scripts | `be/scripts/w06-06/seed-3year-dataset.sql`, `be/scripts/w06-06/run-w06-06-rehearsal.ps1` |
| Sanitized Evidence Manifest | `docs/acceptance/w06-06-rehearsal-evidence-manifest.json` |

### 1.1 Migration Parity Pre-Check (`EXECUTED_PASS`)

Executed `be/scripts/test-postgres-migrations.ps1` against PostgreSQL 18.6 on baseline `1e19a2ad906f5b033dd0de44ed36a706d3359302`:
- **Result:** Exit `0` — `Verified fresh and upgrade parity through 20261205152119_MonthlyReportConcurrencyAndTriggerHardening (22 -> 31 migrations). Six legacy fixture rows were preserved.`

---

## 2. Three-Year Synthetic Dataset (`EXECUTED_PASS`)

Generated deterministically via `be/scripts/w06-06/seed-3year-dataset.sql` using `md5('mt3y:...')` UUIDs and realistic Vietnamese preschool domain data, followed by real API workflows in `run-w06-06-rehearsal.ps1` (6 synthetic food-only JPEG photo uploads/reviews, 1 approved Vietnamese monthly report `R1`, 1 Inspector redaction check, 1 post-approval nutrient + supplier legal name correction, and 1 recomputed artifact `A1`).

### 2.1 Generation Parameters & Scale

| Parameter | Value |
|---|---|
| Academic Years | `2024-2025`, `2025-2026`, `2026-2027` (3 years) |
| Classes / Year | `10` Vietnamese classes/year (`30` total: `Lớp Mầm/Chồi/Lá`) |
| Distinct Students | `500` (`300` active/year; `930` enrollment history rows incl. `30` mid-year transfers) |
| School Days / Year | `200` weekdays/year (`600` total school days) |
| Meals / Day | `3` (`Breakfast`, `Lunch`, `Snack` = `1,800` `MealDays`) |
| Serving Graph Density | `2` dishes/serving × `2` ingredient uses/dish × `2` split source allocations/use (60/40) |
| Seed Duration | `14.28 s` (incl. `ANALYZE`) |
| Total Counted Rows | **`343,753`** |
| PostgreSQL Database Size | **`98,612,927` bytes (~94.0 MB)** |
| Referential Integrity | All FK constraints enforced by PostgreSQL 18.6; zero invalid FKs, zero duplicate IDs, non-null synthetic `Contact` on supplier revisions, consistent historical revisions |

### 2.2 Per-Table Row Counts (Baseline Snapshot Before Benchmark Writes)

| Table | Rows | Table | Rows |
|---|---:|---|---:|
| `AcademicYears` | 3 | `Menus` | 1,800 |
| `AspNetUsers` | 6 | `MenuVersions` | 1,800 |
| `Classes` | 30 | `MenuItems` | 3,600 |
| `Students` | 500 | `MenuTransitions` | 3,600 |
| `Enrollments` | 930 | `PortionSettlements` | 19,800 |
| `ParentStudents` | 1 | `SettlementAcknowledgements` | 1,800 |
| `InspectorGrants` | 1 | `MealAbsences` | 1,800 |
| `Ingredients` | 12 | `MealRegistrations` | 1,800 |
| `IngredientVersions` | 25 | `MealCalendarAudits` | 60 |
| `Recipes` | 8 | `PortionAmendments` | 600 |
| `RecipeVersions` | 8 | `PortionAmendmentResolutions` | 600 |
| `RecipeIngredients` | 14 | `Servings` | 18,000 |
| `Suppliers` | 6 | `ServingVersions` | 18,900 |
| `SupplierRevisions` | 13 | `ServedDishes` | 37,800 |
| `IngredientSourceEntries` | 720 | `IngredientUses` | 75,600 |
| `IngredientSourceEntryVersions` | 900 | `SourceAllocations` | 151,200 |
| `MealDays` | 1,800 | `ServingPhotos` / `Reviews` | 6 / 5 |
| `MonthlyReports` / `DraftVersions` / `Approvals` / `Recomputations` / `InspectorScopes` | 1 / 1 / 1 / 1 / 1 | **Total Counted Rows** | **343,753** |

---

## 3. NFR-06 Performance Benchmark Results & Methodology (`EXECUTED_PASS` — Rehearsal Only)

### 3.1 Methodology

- **Target Host:** Local `Release` `MealTrace.Api` connected to the 343,753-row ephemeral PostgreSQL 18.6 database on `127.0.0.1`.
- **Protocol:** Concurrency `1`; **`3` warmup requests** (recorded separately, excluded from summary percentiles) followed by **`30` measured requests**; **`0` retries**; all status codes, `409`/`422`/failures, and per-request durations recorded verbatim in `docs/acceptance/w06-06-rehearsal-evidence-manifest.json`.
- **Read vs Write Separation:**
  - **A / A2 (Read-only, Class Register / Portions, NFR-06 target `<= 5,000 ms`):** `GET /api/classes/{classId}/students` and `GET /api/meal-days/{mealDayId}/portions` as authenticated `TEACHER`.
  - **B (Read-only, Monthly Report Preview, NFR-06 target `<= 10,000 ms`):** `POST /api/report-drafts/preview` (1-month scope: `2026-10-01`..`2026-10-31`, `Lớp Mầm 1`, 3 meals/day) as authenticated `ADMIN`.
  - **C (Write, Draft Creation, NFR-06 target `<= 10,000 ms`):** `POST /api/admin/reports/drafts` with a **unique `clientRequestId` UUID per request** across **33 disjoint non-overlapping 1-month class scopes** (3 warmup + 30 measured), verifying `MonthlyReports` row growth = `33` (`1 -> 34`) with zero idempotency replays and zero `409`/`422` conflicts.
- **Governance Caveat:** The 30-request/p95 statistical protocol is **proposed** and still requires reviewer sign-off before formal BM04 acceptance.

### 3.2 Measured Summary (30 Measured Requests Each, 0 Retries, 0 Failures)

| Series | Endpoint & Mode | Target | Warmup (3 reqs, ms) | Status Counts | Min (ms) | Avg (ms) | p50 (ms) | p95 (ms) | Max (ms) | Failures / 409 / 422 | Rehearsal Verdict |
|---|---|---:|---|---|---:|---:|---:|---:|---:|---:|---|
| **A** | `GET /api/classes/{id}/students` (Read-only) | `<= 5000 ms` | `43.83, 10.26, 5.33` | `200: 30` | `4.058` | `5.644` | `5.436` | `6.936` | `9.939` | `0 / 0 / 0` | `EXECUTED_PASS` |
| **A2** | `GET /api/meal-days/{id}/portions` (Read-only) | `<= 5000 ms` | `49.19, 8.03, 5.45` | `200: 30` | `5.229` | `5.712` | `5.638` | `6.571` | `6.704` | `0 / 0 / 0` | `EXECUTED_PASS` |
| **B** | `POST /api/report-drafts/preview` (Read-only) | `<= 10000 ms` | `46.27, 53.09, 49.55` | `200: 30` | `34.464` | `43.411` | `37.593` | `57.428` | `71.409` | `0 / 0 / 0` | `EXECUTED_PASS` |
| **C** | `POST /api/admin/reports/drafts` (Write, unique `clientRequestId`) | `<= 10000 ms` | `94.27, 98.25, 80.00` | `201: 30` | `60.575` | `73.959` | `71.808` | `95.532` | `106.135` | `0 / 0 / 0` | `EXECUTED_PASS` |

> [!NOTE]
> Even **max** latency on the heaviest write operation (`106.135 ms`) is ~94× faster than the `10,000 ms` NFR-06 ceiling on local loopback PostgreSQL 18.6. Formal Staging measurements will add WAN/TLS network RTT and shared cloud DB contention, so local latency proves query/index/app-layer headroom rather than Staging SLA compliance.

---

## 4. Vietnamese PDF Visual & Structural Inspection (`EXECUTED_PASS` with UX Observations)

Two genuine monthly PDFs were generated from the live `MealTrace.Api` `MonthlyReportPdfExport` writer (PdfSharp + embedded `MealTrace.Api.Fonts.NotoSans-Regular.ttf`) using synthetic Vietnamese data for `2026-10-01`..`2026-10-31` (`Lớp Mầm 1`, 22 school days × 3 meals = 66 meal servings):

1. **`sample-vn-as-approved.pdf`** (preserved locally in scratch; **50 pages**, `144,127` bytes, SHA-256 `fc20c0a085d91fec57f814498dc8b5e8d6825edd957ac96853e9510f47d91997`):
   - Report ID `b1decb31-2e27-40ef-8edd-0413e99cc247`, `ApprovedHash = f62c4ad537a01ab86c7b1a75f4a9da227e2a447dda08c5dd7f5c90fc4d809f1b`.
   - Also verified Inspector export endpoint redaction & headers: `SupplierContact` redacted (`inspectorRedactedOk = true`), `Cache-Control: no-store, private`, `X-Content-Type-Options: nosniff`.
2. **`sample-vn-recomputed.pdf`** (preserved locally in scratch; **59 pages**, `155,866` bytes, SHA-256 `c09ae4f4ecdddda932633ca37e6cfa8835f113e2860d40370c6b808e0642d377`):
   - Recomputed artifact `A1 = b57a6334-01dd-4faa-9925-3e931456f65c` generated **only after** a valid post-approval data correction:
     - Egg (`Trứng gà ta`) nutrient version bumped `+10 kcal/100g` (`156 -> 166 kcal/100g`).
     - Supplier legal name updated: `HTX Nông sản Hữu cơ Đà Lạt` -> `HTX Nông sản Hữu cơ Đà Lạt (Cập nhật giấy phép 2026)` with Vietnamese reason `Cập nhật tên pháp lý theo giấy chứng nhận ATTP mới`.

### 4.1 Visual Inspection Findings (Pages Rendered & Inspected)

- **Vietnamese Diacritics & Embedded Font (`PASS`):** `NotoSans-Regular.ttf` is embedded and renders all Vietnamese tone marks and stacked diacritics (`ă, â, đ, ê, ô, ơ, ư`, sắc/huyền/hỏi/ngã/nặng) cleanly across headers, reasons, diff entries, and supplier names (`Cập nhật tên pháp lý theo giấy chứng nhận ATTP mới`, `HTX Nông sản Hữu cơ Đà Lạt (Cập nhật giấy phép 2026)`, `Trang trại Trứng Sạch Bình Dương`, `CTCP Thủy sản Tươi sống Miền Tây`, `Cơ sở Gạo Thơm Đặc sản Sóc Trăng`, `Nhà máy Sữa Tươi Dinh dưỡng Sài Gòn`). Zero tofu boxes (`□`) or replacement characters (`?`).
- **Governance Metadata (`PASS`):** `ApprovedHash`, recomputed `SHA-256`, `AlgorithmVersion` (`actual-use-v2-monthly`), `RoundingVersion` (`monthly-sum-away-from-zero-v1`), actor ID, timestamps (`ApprovedAt`, `RecomputedAt`, `ValidAt`, `KnownAt`), and Vietnamese reason are all present.
- **Source Lineage (`PASS`):** Full 60/40 split physical source trace (`Nguồn thực phẩm / Physical source trace`) lists receipt dates, lot codes (`LO-2610-*`), supplier revisions, supplier names, and allocated quantities.
- **Recomputed Comparison (`PASS`):** Exact deterministic delta verified: `Delta kcal: approved 401430.70000000000; recomputed 403388.70000000000; delta 1958.00000000000` (`+10 kcal/100g × 890g edible/day × 22 days = +1,958.0 kcal`), with `NUTRIENT_VERSION`, `SUPPLIER_REVISION`, and `SUPPLIER_NAME` diffs rendered cleanly.
- **Script-Side Encoding Bug Caught & Fixed During Rehearsal:** On the first rehearsal run, piping post-approval SQL via PowerShell 5.1 stdin to `psql` corrupted UTF-8 Vietnamese diacritics in the v3 supplier name/reason to `?` (`HTX N?ng s?n...`). Fixed in `run-w06-06-rehearsal.ps1` (`Invoke-Psql` now writes UTF-8 without BOM to a temp file and invokes `psql -f` with `PGCLIENTENCODING=UTF8`), re-ran cleanly, and re-verified `sample-vn-recomputed.pdf` visually (zero `?` characters).

### 4.2 Non-Blocking Layout / UX Observations (Honest Disclosure — No Production Code Modified)

1. **Plain text-flow layout (no bordered tables):** `MonthlyReportPdfExport.cs` writes wrapped 9pt lines sequentially on A4 portrait (`width = 510`, break at `y > 790`), rather than structured bordered tables.
2. **Mid-block page breaks:** Multi-line meal serving and source-allocation blocks can split across page boundaries (e.g., an `Input` or `Source` line starting near the bottom of one page and continuing on the next).
3. **No running header/footer or page numbers:** Pages do not show `Page X of Y` or a repeating report title/period header.
4. **Raw UUIDs and unstripped trailing zeros:** `Classes` and `Approved by` / `Recomputed by` display raw GUIDs; numeric contributions print high-precision trailing zeros (e.g., `169.95000000000g`).
5. **Document length:** A single class × 1 month spans **50 pages** (`as-approved`) / **59 pages** (`recomputed`) due to verbose per-allocation text lines.

---

## 5. Consistent Quiesced Backup & Restore Rehearsal (`EXECUTED_PASS`)

Executed on the isolated local PostgreSQL 18.6 cluster and isolated `LocalPhotoStorage` directory (zero shared infrastructure touched):

1. **Write-Quiesced Recovery Point:** Stopped primary `MealTrace.Api` host cleanly (zero active writers).
2. **Paired Backup:** Captured `pg_dump -Fc` (`rehearsal-backup.dump`, `21,881,015` bytes, SHA-256 `ea9f536f...`) and `Compress-Archive` of `photos-primary` (`rehearsal-photos-backup.zip`, `62,303` bytes, SHA-256 `5998898b...`) together.
3. **Isolated Restore:** Restored to a **different** disposable database (`mealtrace_restore_verify`) via `pg_restore` and a **different** photo root (`photos-restored`), then booted a fresh `MealTrace.Api` instance against the restored target.
4. **Post-Restore Verification (15/15 Checks `PASS`):**

| Check | Expected | Observed | Status |
|---|---|---|---|
| Restored `__EFMigrationsHistory` count | `31` | `31` | `EXECUTED_PASS` |
| Restored `ApprovedHash` matches pre-backup | `true` | `f62c4ad5...` (`true`) | `EXECUTED_PASS` |
| CSV export (`as-approved`) HTTP status & SHA-256 match | `200` / `true` | `200` / `true` (`cc0298b1...`) | `EXECUTED_PASS` |
| PDF export (`as-approved`) HTTP status | `200` | `200` | `EXECUTED_PASS` |
| PDF export (`recomputed`) HTTP status | `200` | `200` | `EXECUTED_PASS` |
| Approved photo download — Parent PA (authorized) | `200` + SHA match | `200` + `true` (`289c7e8a...`) | `EXECUTED_PASS` |
| Approved photo download — Admin A (authorized) | `200` + SHA match | `200` + `true` (`289c7e8a...`) | `EXECUTED_PASS` |
| Approved photo download — Parent PX (unrelated parent) | `403` | `403` | `EXECUTED_PASS` |
| Approved photo download — Anonymous (unauthenticated) | `401` | `401` | `EXECUTED_PASS` |
| Pending photo download — Parent PA | `403` | `403` | `EXECUTED_PASS` |
| Rejected photo download — Parent PA | `403` | `403` | `EXECUTED_PASS` |
| Bidirectional DB ↔ Disk photo reference parity | `db=6, disk=6, missing=0, orphan=0` | `db=6, disk=6, missing=0, orphan=0` | `EXECUTED_PASS` |

5. **Cleanup:** Stopped restored API, dropped `mealtrace_restore_verify`, removed `photos-restored`, and stopped ephemeral PostgreSQL cluster cleanly.

---

## 6. Execution Status Matrix & Explicit List of Items Not Run

| Workstream / Item | Status | Notes |
|---|---|---|
| 3-year deterministic SQL seeder & rehearsal harness (`be/scripts/w06-06/`) | `IMPLEMENTED` | Committed on `test/w06-06-performance-recovery` |
| Fresh & upgrade 31-migration parity (`test-postgres-migrations.ps1`) | `EXECUTED_PASS` | `22 -> 31`, 6 legacy fixture rows preserved |
| 3-year dataset generation (`343,753` rows, ~94.0 MB) on disposable PG 18.6 | `EXECUTED_PASS` | Zero FK errors, zero shared DB access |
| NFR-06 local benchmark A/A2/B/C (3 warmup + 30 measured, 0 retries) | `EXECUTED_PASS` | Rehearsal only; all p95 & max well under 5s/10s |
| Vietnamese PDF generation & visual inspection (`as-approved` + `recomputed`) | `EXECUTED_PASS` | Diacritics/hash/lineage/diff verified; UX notes logged |
| Isolated write-quiesced PG + `LocalPhotoStorage` backup & restore | `EXECUTED_PASS` | 15/15 checks passed, 0 bidirectional orphans |
| Production code defects found | `NONE` | No production code modified |
| Reviewer sign-off on proposed 30-request/p95 NFR-06 methodology | `BLOCKED` | Requires formal reviewer approval before BM04 |
| Staging / dedicated non-shared cloud DB performance & backup/restore run | `BLOCKED` | Awaits isolated Staging DB/storage provisioning |
| Formal BM04 acceptance for `W06-06` on frozen RC SHA | `NOT_RUN` | Remains `NOT_RUN` per governance rules |
| Multi-user concurrent load test (`concurrency > 1`) & FE/Mobile E2E timing | `NOT_RUN` | Out of scope for single-client BE rehearsal; awaits FE/Mobile handoff |

---

## 7. Verdict: Engineering Readiness vs Formal BM04

- **W06-06 Isolated Engineering Rehearsal Verdict:** **`ENGINEERING GO`** — On baseline `1e19a2ad906f5b033dd0de44ed36a706d3359302`, the backend schema (31 migrations), 3-year query/write paths, Vietnamese PDF font/governance/diff export, Inspector redaction, and paired PostgreSQL + `LocalPhotoStorage` backup/restore all passed end-to-end with zero production defects.
- **Formal BM04 Acceptance Verdict:** **`NOT_RUN`** — Cannot be promoted to BM04 `PASS` until (1) reviewer signs off on the NFR-06 30-request/p95 protocol, (2) a dedicated non-shared Staging environment (separate from Nam's shared Dev DB) is provisioned for cloud-hosted performance and backup/restore execution, (3) pending FE/Mobile handoffs and open policy/ledger items (`W06-02` Policy A, `W06-03` Option D, `W06-04` `404` vs `409`, `W06-05` `LD-01`) are closed, and (4) the formal Release Candidate SHA is frozen.
