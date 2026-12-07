# MealTrace — W06-06 Three-Year Performance, Vietnamese PDF & Recovery Engineering Rehearsal

> [!IMPORTANT]
> **GOVERNANCE BOUNDARY — ENGINEERING REHEARSAL ONLY.**
> This document records an **isolated local engineering rehearsal** for `W06-06` executed against a disposable PostgreSQL 18.6 cluster and isolated `LocalPhotoStorage`.
> - **THIS IS NOT FORMAL BM04 ACCEPTANCE.**
> - **Formal BM04 status for `W06-06` (and all 30 BM04 cases) remains `NOT_RUN`.**
> - The proposed **30-request / p95 NFR-06 measurement protocol** still requires formal reviewer sign-off before BM04 acceptance.
> - **Zero** commands, dumps, restores, or schema operations were executed against any shared Supabase, Dev, Staging, Production, or Golden database.

---

## 1. Baseline, Isolation & Environment

| Field | Value |
|---|---|
| Repository | `AliceAlicek2304/MealTrace` |
| Verified `origin/main` Baseline SHA | `1e19a2ad906f5b033dd0de44ed36a706d3359302` (`1e19a2a`, PR #29) |
| Previous Rehearsal Commit | `1f98e53a3214632f6e0c47430a9fa956e2588c04` (`1f98e53`) |
| Rehearsal Branch | `test/w06-06-performance-recovery` |
| Isolated Worktree | `D:\Capstone\MealTrace-w06-06` (no edits to Report 5 or BE3 worktrees) |
| Latest Fresh Rehearsal Run (UTC) | `2026-12-07T02:42:16Z` (Run ID `41f7d6c6419942e19f40e93a424888e8`) |
| OS | `Microsoft Windows 11 Pro 10.0.26100` |
| CPU | `AMD Ryzen 5 4600H with Radeon Graphics` (6 cores / 12 logical) |
| RAM | `15.37 GB` |
| .NET SDK / Build | `.NET 8.0.421` (`Release` build, `0` warnings, `0` errors) |
| PostgreSQL Engine | `PostgreSQL 18.6` (`C:\Program Files\PostgreSQL\18\bin`) |
| Database Isolation | Ephemeral local `initdb` cluster on `127.0.0.1:<random-port>`, fail-closed `ArtifactDir` + SQL preflight sentinel, stopped & verified via `pg_ctl status` (exit `3`) |
| EF Core Migration Chain | `31` migrations through `20261205152119_MonthlyReportConcurrencyAndTriggerHardening` |
| Reproducible Scripts | `be/scripts/w06-06/seed-3year-dataset.sql`, `be/scripts/w06-06/run-w06-06-rehearsal.ps1` |
| Sanitized Evidence Manifest | `docs/acceptance/w06-06-rehearsal-evidence-manifest.json` |

### 1.1 Migration Parity Pre-Check (`EXECUTED_PASS`)

Executed `be/scripts/test-postgres-migrations.ps1` against PostgreSQL 18.6 on baseline `1e19a2ad906f5b033dd0de44ed36a706d3359302`:
- **Result:** Exit `0` — `Verified fresh and upgrade parity through 20261205152119_MonthlyReportConcurrencyAndTriggerHardening (22 -> 31 migrations). Six legacy fixture rows were preserved.`

### 1.2 Harness Safety Hardening & Negative-Test Verification (`EXECUTED_PASS`)

All three P1 safety findings from the independent Codex review were implemented and verified via disposable local negative tests (zero shared DBs or unrelated processes touched):

| Finding | Implemented Guard | Disposable Local Verification | Status |
|---|---|---|---|
| **P1-1: Fail-Closed `ArtifactDir`** (`run-w06-06-rehearsal.ps1`) | Normalizes `ArtifactDir` before any writes; rejects existing directories (even empty), filesystem roots, repo/worktree overlaps, and reparse-point/junction/symlink traversal; creates `.w06-06-run-owner.json` exclusively (`CreateNew`); keeps `pgdata`, `photos-primary`, `photos-restored`, dumps, zips, logs, and `tmp-sql` strictly inside the run-owned root; validates subtree ownership & absence of reparse points before `Expand-Archive` and `Remove-Item -Recurse`; removes unsafe `-Force`; never recursively deletes `ArtifactDir` itself. | Tested 6 negative paths: (a) existing non-empty dir -> exit `1`, `sentinel.txt` preserved; (b) existing empty dir -> exit `1`; (c) filesystem root `D:\` -> exit `1`; (d) repo root -> exit `1`; (e) repo subdir -> exit `1`; (f) junction ancestor (`mklink /J`) -> exit `1`. | `EXECUTED_PASS` |
| **P1-2: Hard SQL Preflight** (`seed-3year-dataset.sql`) | `\set ON_ERROR_STOP on` + in-transaction `DO $$` preflight before the first `INSERT` verifying: `current_database() = 'mealtrace_perf_3y'`, `inet_server_addr() IS NOT NULL AND host(inet_server_addr()) = '127.0.0.1'`, `server_version_num` in `180000..189999`, `current_user = 'mealtrace_w0606'`, and `pg_catalog.shobj_description` matching `'mealtrace:w06-06:rehearsal:sentinel=' \|\| :'run_sentinel'`. | Tested 4 negative targets on a disposable local PG 18.6 cluster: (a) wrong DB (`postgres`); (b) IPv6 `::1`; (c) wrong user (`other_user`); (d) wrong sentinel. All 4 aborted with `psql` exit `3` (`W06-06 PREFLIGHT ABORT`) before any `INSERT`. | `EXECUTED_PASS` |
| **P1-3: Reliable PG Lifecycle & Cleanup** (`run-w06-06-rehearsal.ps1`) | Tracks `$pgDataInitialized` independently of startup success; inspects actual state with `pg_ctl status`; attempts `pg_ctl -m fast -w -t 30 stop` on any run-owned PGDATA even after partial startup failures; verifies shutdown via `pg_ctl status` (exit `3`); preserves `$primaryError` and reports `$cleanupErrors` separately with nonzero exit; never kills unrelated processes or unverified PIDs; preserves logs and clears secret env vars cleanly. | Tested on disposable local PG 18.6 cluster: (a) running cluster (`status=0`) stopped cleanly and verified (`status=3`); (b) corrupt/stale `postmaster.pid` surfaced observable nonzero `pg_ctl stop` (`exit=1`) with no blind PID kill; (c) fresh 7-phase rehearsal ended with `pg_ctl status` exit `3`. | `EXECUTED_PASS` |

---

## 2. Three-Year Synthetic Dataset (`EXECUTED_PASS`)

Generated deterministically via `be/scripts/w06-06/seed-3year-dataset.sql` using `md5('mt3y:...')` UUIDs and realistic Vietnamese preschool domain data, followed by real API workflows in `run-w06-06-rehearsal.ps1` (6 synthetic food-only JPEG photo uploads/reviews, 1 approved Vietnamese monthly report `R1`, 1 Inspector redaction check, 1 post-approval nutrient + supplier legal name correction, and 1 recomputed artifact `A1`).

### 2.1 Generation Parameters & Scale (Fresh Run `41f7d6c6419942e19f40e93a424888e8`)

| Parameter | Value |
|---|---|
| Academic Years | `2024-2025`, `2025-2026`, `2026-2027` (3 years) |
| Classes / Year | `10` Vietnamese classes/year (`30` total: `Lớp Mầm/Chồi/Lá`) |
| Distinct Students | `500` (`300` active/year; `930` enrollment history rows incl. `30` mid-year transfers) |
| School Days / Year | `200` weekdays/year (`600` total school days) |
| Meals / Day | `3` (`Breakfast`, `Lunch`, `Snack` = `1,800` `MealDays`) |
| Serving Graph Density | `2` dishes/serving × `2` ingredient uses/dish × `2` split source allocations/use (60/40) |
| Seed Duration | `14.91 s` (incl. P1-2 SQL preflight + `ANALYZE`) |
| Total Counted Rows | **`343,753`** |
| PostgreSQL Database Size | **`98,621,119` bytes (~94.1 MB)** |
| Clean Baseline Dump (`perf-3y-baseline.dump`) | `18,223,228` bytes, SHA-256 `cbcb1d2461fced1d7888f631e0af51435d0a7b329deb14fbf8b47d06e1c1cb15` (preserved locally in scratch, not committed) |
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
  - **B (Read-only, Monthly Report Preview, NFR-06 target `<= 10,000 ms`):** `POST /api/report-drafts/preview` (1-month scope: **`2026-09-01`..`2026-09-30`**, September 2026, `Lớp Mầm 1`, 3 meals/day: `Breakfast`, `Lunch`, `Snack`) as authenticated `ADMIN`.
  - **C (Write, Draft Creation, NFR-06 target `<= 10,000 ms`):** `POST /api/admin/reports/drafts` with a **unique `clientRequestId` UUID per request** across **33 disjoint non-overlapping 1-month class scopes** (3 warmup + 30 measured), verifying `MonthlyReports` row growth = `33` (`1 -> 34`) with zero idempotency replays and zero `409`/`422` conflicts.
- **Governance Caveat:** The 30-request/p95 statistical protocol is **proposed** and still requires reviewer sign-off before formal BM04 acceptance.

### 3.2 Measured Summary — Fresh Run (`2026-12-07T02:42:16Z`, 30 Measured Requests Each, 0 Retries, 0 Failures)

| Series | Endpoint, Scope & Mode | Target | Warmup (3 reqs, ms) | Status Counts | Min (ms) | Avg (ms) | p50 (ms) | p95 (ms) | Max (ms) | Failures / 409 / 422 | Rehearsal Verdict |
|---|---|---:|---|---|---:|---:|---:|---:|---:|---:|---|
| **A** | `GET /api/classes/{id}/students` (Read-only) | `<= 5000 ms` | `43.68, 10.81, 4.62` | `200: 30` | `4.175` | `5.325` | `5.172` | `6.669` | `7.339` | `0 / 0 / 0` | `EXECUTED_PASS` |
| **A2** | `GET /api/meal-days/{id}/portions` (Read-only) | `<= 5000 ms` | `51.17, 8.13, 4.91` | `200: 30` | `4.696` | `5.488` | `5.419` | `6.682` | `6.716` | `0 / 0 / 0` | `EXECUTED_PASS` |
| **B** | `POST /api/report-drafts/preview` (`2026-09-01`..`2026-09-30`, Read-only) | `<= 10000 ms` | `56.22, 48.07, 49.02` | `200: 30` | `32.792` | `43.984` | `39.212` | `59.433` | `62.054` | `0 / 0 / 0` | `EXECUTED_PASS` |
| **C** | `POST /api/admin/reports/drafts` (Write, unique `clientRequestId`) | `<= 10000 ms` | `112.11, 68.94, 73.64` | `201: 30` | `62.759` | `73.110` | `70.898` | `93.632` | `104.840` | `0 / 0 / 0` | `EXECUTED_PASS` |

### 3.3 Comparison vs Previous Rehearsal Run (`1f98e53`)

| Series | Previous p50 / p95 / Max (ms) (`1f98e53`) | Fresh p50 / p95 / Max (ms) (v2) | Delta Assessment |
|---|---|---|---|
| **A** | `5.436 / 6.936 / 9.939` | `5.172 / 6.669 / 7.339` | Consistent (~0.26 ms faster p50; normal local jitter) |
| **A2** | `5.638 / 6.571 / 6.704` | `5.419 / 6.682 / 6.716` | Consistent (~0.22 ms faster p50; normal local jitter) |
| **B** (`2026-09-01`..`2026-09-30`) | `37.593 / 57.428 / 71.409` | `39.212 / 59.433 / 62.054` | Consistent (~1.6 ms p50 variance, 9.4 ms lower max; normal local OS scheduling jitter) |
| **C** | `71.808 / 95.532 / 106.135` | `70.898 / 93.632 / 104.840` | Consistent (~0.9 ms faster p50; identical `rowGrowth = 33`) |

> [!NOTE]
> Even **max** latency on the heaviest write operation (`104.840 ms`) is ~95× faster than the `10,000 ms` NFR-06 ceiling on local loopback PostgreSQL 18.6. Formal Staging measurements will add WAN/TLS network RTT and shared cloud DB contention, so local latency proves query/index/app-layer headroom rather than Staging SLA compliance.

---

## 4. Vietnamese PDF Evidence (Separated Categories)

Two genuine monthly PDFs were generated from the live `MealTrace.Api` `MonthlyReportPdfExport` writer (PdfSharp + embedded `MealTrace.Api.Fonts.NotoSans-Regular.ttf`) using synthetic Vietnamese data for `2026-10-01`..`2026-10-31` (`Lớp Mầm 1`, 22 school days × 3 meals = 66 meal servings):

1. **`sample-vn-as-approved.pdf`** (preserved locally in scratch, not committed; **50 pages**, `144,131` bytes, SHA-256 `1f6dc405fc84c5a819ca00f9c22b78ade73e1a31e6cea71d79520145479ce3f1`):
   - Report ID `0305ef02-705f-41e1-a8e8-5759432c495a`, `ApprovedHash = e9b2eeb795c24789a968a5587b3a2dc6cab01bd1256fbff98e26901cc5f61247`.
   - Inspector export endpoint verified: `SupplierContact` redacted (`inspectorRedactedOk = true`), `Cache-Control: no-store, private`, `X-Content-Type-Options: nosniff`.
2. **`sample-vn-recomputed.pdf`** (preserved locally in scratch, not committed; **59 pages**, `155,866` bytes, SHA-256 `b8ff901aff74a06f588c1500eef8b53ab1464eed9fe1c60b267ca4e5b5ec3ba7`):
   - Recomputed artifact `A1 = 736de9ed-5acc-43e0-99b4-9fc167bc0a51` generated **only after** a valid post-approval data correction:
     - Egg (`Trứng gà ta`) nutrient version bumped `+10 kcal/100g` (`156 -> 166 kcal/100g`).
     - Supplier legal name updated: `HTX Nông sản Hữu cơ Đà Lạt` -> `HTX Nông sản Hữu cơ Đà Lạt (Cập nhật giấy phép 2026)` with Vietnamese reason `Cập nhật tên pháp lý theo giấy chứng nhận ATTP mới`.

### 4.1 Independent PDF Evaluation Categories

| Category | Verdict | Provenance & Basis |
|---|---|---|
| **A. Vietnamese font & encoding** | **`AUTHOR-REPORTED EXECUTED_PASS`** | Local visual inspection of rendered pages from both fresh uncommitted binary PDFs (`sample-vn-as-approved.pdf` and `sample-vn-recomputed.pdf`) confirmed embedded `NotoSans-Regular` subset renders all Vietnamese diacritics (`ă, â, đ, ê, ô, ơ, ư`, tone marks) cleanly with zero tofu (`□`) or `?` replacement characters. **Independent review caveat:** Because binary PDFs are not committed to Git, Codex could not independently inspect their rendered visual appearance; visual verification remains author-reported. |
| **B. Report metadata, hashes, source lineage & recomputed comparison** | **`EXECUTED_PASS`** | Backed by live API responses, CSV/PDF export SHA-256 manifest checks, Inspector redaction header checks (`Cache-Control: no-store, private`, `X-Content-Type-Options: nosniff`, `inspectorRedactedOk = true`), and deterministic recomputed delta (`Delta kcal: approved 401430.70000000000; recomputed 403388.70000000000; delta 1958.00000000000` = `+10 kcal/100g × 890g edible/day × 22 days`), with `NUTRIENT_VERSION`, `SUPPLIER_REVISION`, and `SUPPLIER_NAME` diffs and 60/40 split source trace (`LO-2610-*`). |
| **C. PDF usability & readability** | **`NEEDS_UX_IMPROVEMENT / NOT_FORMALLY_ACCEPTED`** | Overall PDF usability is **not** claimed as `PASS`. See explicit layout/readability findings in §4.2 below. No production PDF rendering code was modified in this PR. |

### 4.2 PDF Usability / Readability Findings & Follow-Up (Retained Explicitly)

1. **Document length:** A single class × 1 month spans **50 pages** (`as-approved`) and **59 pages** (`recomputed`) due to verbose per-allocation plain text lines.
2. **No repeated headers or page numbers:** Pages lack repeating report title/period headers and `Page X of Y` footers.
3. **Mid-block page breaks:** Multi-line meal serving and source-allocation blocks can split across page boundaries.
4. **Raw GUID display:** `Classes`, `Approved by`, `Recomputed by`, `serving`, `Input`, `Source`, and revision fields display raw GUIDs instead of human-friendly names/codes.
5. **Excessively long decimal formatting:** Numeric weights and contributions print unstripped high-precision trailing zeros (e.g., `169.95000000000g`, `401430.70000000000`).
6. **Plain text-flow layout (no bordered tables):** `MonthlyReportPdfExport.cs` writes sequential wrapped 9pt lines on A4 portrait (`width = 510`, break at `y > 790`) rather than structured tables.

- **Follow-Up Disposition:** Logged as a **separate PDF UX improvement follow-up** (compact table pagination, repeating headers/page numbers, human-readable labels, trimmed decimal formatting). Because no formal PDF UX threshold is currently defined in the functional contract, this is tracked as a UX enhancement rather than falsely labeled a production functional defect, and production PDF rendering was intentionally left unmodified in this PR.

---

## 5. Consistent Quiesced Backup & Restore Rehearsal (`EXECUTED_PASS` — 16/16 Assertions)

Executed on the isolated local PostgreSQL 18.6 cluster and isolated `LocalPhotoStorage` directory (zero shared infrastructure touched):

1. **Write-Quiesced Recovery Point:** Stopped primary `MealTrace.Api` host cleanly (zero active writers).
2. **Paired Backup:** Captured `pg_dump -Fc` (`rehearsal-backup.dump`, `21,881,234` bytes, SHA-256 `c5d14ca7ba2c0d2fc6a06e21ec24b1ec1811f9a7d98bddd3b3cbf9af9685ab26`) and `Compress-Archive` of `photos-primary` (`rehearsal-photos-backup.zip`, `62,303` bytes, SHA-256 `a785e3b817c1c253d717d8ef37fa227858bbaf778d6ff2dff1c01dfed86bf8bc`) together.
3. **Isolated Restore:** Restored to a **different** disposable database (`mealtrace_restore_verify`) via `pg_restore` and a **different** photo root (`photos-restored`, inside the run-owned `ArtifactDir` after ownership + reparse-point checks), then booted a fresh `MealTrace.Api` instance against the restored target.
4. **Post-Restore Verification — Exact 16/16 Individually Evaluated Assertions (`allChecksPassed = true`):**

| # | Assertion Key (`w06-06-restore.json`) | Expected | Observed | Status |
|---:|---|---|---|---|
| 1 | `01_migrationsCountEquals31` | `31` | `31` | `EXECUTED_PASS` |
| 2 | `02_approvedHashMatchesPreBackup` | `e9b2eeb7...` (`true`) | `e9b2eeb7...` (`true`) | `EXECUTED_PASS` |
| 3 | `03_csvExportStatus200` | `200` | `200` | `EXECUTED_PASS` |
| 4 | `04_csvExportSha256MatchesPreBackup` | `0a2523a5...` (`true`) | `0a2523a5...` (`true`) | `EXECUTED_PASS` |
| 5 | `05_pdfAsApprovedStatus200` | `200` | `200` | `EXECUTED_PASS` |
| 6 | `06_pdfRecomputedStatus200` | `200` | `200` | `EXECUTED_PASS` |
| 7 | `07_parentPAApprovedPhotoStatus200` | `200` | `200` | `EXECUTED_PASS` |
| 8 | `08_parentPAApprovedPhotoSha256Match` | `289c7e8a...` (`true`) | `289c7e8a...` (`true`) | `EXECUTED_PASS` |
| 9 | `09_adminAApprovedPhotoStatus200` | `200` | `200` | `EXECUTED_PASS` |
| 10 | `10_adminAApprovedPhotoSha256Match` | `289c7e8a...` (`true`) | `289c7e8a...` (`true`) | `EXECUTED_PASS` |
| 11 | `11_parentPXDeniedStatus403` | `403` | `403` | `EXECUTED_PASS` |
| 12 | `12_anonymousDeniedStatus401` | `401` | `401` | `EXECUTED_PASS` |
| 13 | `13_pendingPhotoDeniedParentStatus403` | `403` | `403` | `EXECUTED_PASS` |
| 14 | `14_rejectedPhotoDeniedParentStatus403` | `403` | `403` | `EXECUTED_PASS` |
| 15 | `15_dbRowsMissingOnDiskEquals0` | `0` (`dbPhotos = 6`) | `0` (`dbPhotos = 6`) | `EXECUTED_PASS` |
| 16 | `16_diskFilesMissingInDbEquals0` | `0` (`diskPhotos = 6`) | `0` (`diskPhotos = 6`) | `EXECUTED_PASS` |

5. **Cleanup:** Stopped restored API, dropped `mealtrace_restore_verify`, removed `photos-restored` and `tmp-sql` (after ownership + reparse-point verification), and stopped the ephemeral PostgreSQL cluster cleanly (`pg_ctl status` exit `3`).

---

## 6. Execution Status Matrix & Explicit List of Items Not Run

| Workstream / Item | Status | Notes |
|---|---|---|
| 3-year deterministic SQL seeder & hardened rehearsal harness (`be/scripts/w06-06/`) | `IMPLEMENTED` | Committed on `test/w06-06-performance-recovery` |
| Safety hardening negative tests (P1-1 `ArtifactDir`, P1-2 SQL preflight, P1-3 PG lifecycle) | `EXECUTED_PASS` | 12/12 disposable local negative/lifecycle checks passed |
| Fresh & upgrade 31-migration parity (`test-postgres-migrations.ps1`) | `EXECUTED_PASS` | `22 -> 31`, 6 legacy fixture rows preserved |
| 3-year dataset generation (`343,753` rows, ~94.1 MB) on disposable PG 18.6 | `EXECUTED_PASS` | Zero FK errors, zero shared DB access |
| NFR-06 local benchmark A/A2/B/C (3 warmup + 30 measured, 0 retries) | `EXECUTED_PASS` | Rehearsal only; Benchmark B scope `2026-09-01`..`2026-09-30`; all p95 & max well under 5s/10s |
| Vietnamese PDF — A. Font & encoding | `AUTHOR-REPORTED EXECUTED_PASS` | Inspected locally by author on uncommitted binary PDFs; not independently inspected by Codex |
| Vietnamese PDF — B. Metadata, hashes, source lineage & recomputed comparison | `EXECUTED_PASS` | Backed by API responses, Inspector redaction headers, `+1,958.0 kcal` delta & manifest hashes |
| Vietnamese PDF — C. Usability & readability | `NEEDS_UX_IMPROVEMENT / NOT_FORMALLY_ACCEPTED` | 50/59 pages, no headers/page numbers, mid-block splits, raw GUIDs, long decimals; separate UX follow-up logged |
| Isolated write-quiesced PG + `LocalPhotoStorage` backup & restore | `EXECUTED_PASS` | `16/16` individually evaluated assertions passed, 0 bidirectional DB ↔ disk orphans |
| Production code defects found | `NONE` | No production code modified |
| Reviewer sign-off on proposed 30-request/p95 NFR-06 methodology | `BLOCKED` | Requires formal reviewer approval before BM04 |
| Staging / dedicated non-shared cloud DB performance & backup/restore run | `BLOCKED` | Awaits isolated Staging DB/storage provisioning |
| Formal BM04 acceptance for `W06-06` on frozen RC SHA | `NOT_RUN` | Remains `NOT_RUN` per governance rules |
| Multi-user concurrent load test (`concurrency > 1`) & FE/Mobile E2E timing | `NOT_RUN` | Out of scope for single-client BE rehearsal; awaits FE/Mobile handoff |

---

## 7. Verdict: Engineering Readiness vs Formal BM04

- **W06-06 Isolated Engineering Rehearsal Verdict:** **`ENGINEERING GO (Backend Rehearsal — with Separate PDF UX Follow-Up)`** — On baseline `1e19a2ad906f5b033dd0de44ed36a706d3359302` with all 3 P1 safety guards hardened and verified, the backend schema (31 migrations), 3-year query/write paths, report governance/hash/lineage/recomputation exports, Inspector redaction, and paired PostgreSQL + `LocalPhotoStorage` backup/restore (`16/16`) all passed end-to-end with zero production functional defects. PDF visual font/encoding is `AUTHOR-REPORTED EXECUTED_PASS`, while PDF layout/usability remains `NEEDS_UX_IMPROVEMENT / NOT_FORMALLY_ACCEPTED` and is tracked as a separate UX follow-up.
- **Formal BM04 Acceptance Verdict:** **`NOT_RUN`** — Cannot be promoted to BM04 `PASS` until (1) reviewer signs off on the NFR-06 30-request/p95 protocol, (2) a dedicated non-shared Staging environment (separate from Nam's shared Dev DB) is provisioned for cloud-hosted performance and backup/restore execution, (3) pending FE/Mobile handoffs and open policy/ledger items (`W06-02` Policy A, `W06-03` Option D, `W06-04` `404` vs `409`, `W06-05` `LD-01`) are closed, and (4) the formal Release Candidate SHA is frozen.
