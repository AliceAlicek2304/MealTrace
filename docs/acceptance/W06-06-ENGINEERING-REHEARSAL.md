# MealTrace — W06-06 Three-Year Performance, Vietnamese PDF & Recovery Engineering Rehearsal

> [!IMPORTANT]
> **GOVERNANCE BOUNDARY — ENGINEERING REHEARSAL ONLY.**
> This document records an **isolated local engineering rehearsal** for `W06-06` executed against a disposable PostgreSQL 18.6 cluster and isolated `LocalPhotoStorage`.
> - **THIS IS NOT FORMAL BM04 ACCEPTANCE.**
> - **Formal BM04 status for `W06-06` (and all 30 BM04 cases) remains `NOT_RUN`.**
> - The proposed **30-request / p95 NFR-06 measurement protocol** still requires formal reviewer sign-off before BM04 acceptance.
> - **Zero** commands, dumps, restores, or schema operations were executed against any shared Supabase, Dev, Staging, Production, or Golden database.

---

## 1. Baseline, Isolation, Script Provenance & Attestation

### 1.1 Environment & Script Provenance (Source of Truth)

Because the final Round 3 error-reporting fix in `run-w06-06-rehearsal.ps1` (lines `1322–1332` only) was validated and executed in a fresh isolated 7-phase rehearsal **before** committing (`88d872a`), `gitHeadAtExecution` records the previous commit (`a68a54a4f0022514b5af7c6b2e882e6e59834947`) with `M be/scripts/w06-06/run-w06-06-rehearsal.ps1` in the working tree. **The historical executed script SHA-256 hashes below are the source of truth for that rehearsal**; both files remained byte-identical during execution and matched the committed Git blobs at `88d872a`. Earlier standalone safety tests (`S01..S12`) and API lifecycle tests (`A01..A02`) ran on the immediately preceding script hash (`14120291...`, commit `a68a54a`), whose `ArtifactDir`, SQL preflight, PG lifecycle, and API cleanup logic was **not** modified in Round 3. Post-rehearsal, `seed-3year-dataset.sql` received a minimal SonarCloud SQL deduplication refactor (`a32b90dc...`, Codex APPROVED, execution status **`NOT_RERUN`**); all recorded 7-phase rehearsal results remain author-executed historical evidence from the pre-refactor SQL (`8e1ec847...`) and do **not** claim execution of the refactored SQL.

| Field | Value |
|---|---|
| Repository | `AliceAlicek2304/MealTrace` |
| Verified `origin/main` Baseline SHA | `1e19a2ad906f5b033dd0de44ed36a706d3359302` (`1e19a2a`, PR #29) |
| Previous Reviewed HEAD (at execution time) | `a68a54a4f0022514b5af7c6b2e882e6e59834947` (`a68a54a`) |
| Git Worktree Status (at execution time) | `M be/scripts/w06-06/run-w06-06-rehearsal.ps1` |
| Rehearsal Branch | `test/w06-06-performance-recovery` |
| Isolated Worktree | `D:\Capstone\MealTrace-w06-06` (no edits to Report 5 or BE3 worktrees) |
| Final Executed `run-w06-06-rehearsal.ps1` SHA-256 | `4ba5e17e1610b7f3b7bd3cb729ec2eaa2e3a6b7e0d240fd8de82276a4aac2ac0` (unchanged across Round 3 error-reporting tests & fresh 7-phase rehearsal; verified against committed Git blob) |
| Previous `run-w06-06-rehearsal.ps1` SHA-256 (prior unchanged guards `S01..S12`, `A01..A02`) | `141202911c9272fcff2c6d2c0d6b93f38379d26f1d603517c08792520c3eb8de` (commit `a68a54a`) |
| Previously Executed `seed-3year-dataset.sql` SHA-256 (Historical Rehearsal) | `8e1ec84731d08bdc1e938ebd10065ca00972468e134536eb2fa426c45cee80d1` (executed in 7-phase rehearsal; verified against committed Git blob at `88d872a`) |
| Current Refactored `seed-3year-dataset.sql` SHA-256 (SonarCloud Deduplication) | `a32b90dc75ec9c214609bb81bcdfd28f029392c97483ef82c646d1661d0d4279` (Execution status: **`NOT_RERUN`**; post-rehearsal minimal SQL refactor, Codex APPROVED; **not** part of the previous 7-phase rehearsal) |
| Latest Fresh Rehearsal Run (UTC) | `2026-12-07T03:33:00.7795018Z` (Run ID `eb4075c7cdd447a290b9f1d752510952`) |
| OS / CPU / RAM | `Microsoft Windows 11 Pro 10.0.26100` / `AMD Ryzen 5 4600H` (6C/12T) / `15.37 GB` |
| .NET SDK / Build | `.NET 8.0.421` (`Release` build, `0` warnings, `0` errors) |
| PostgreSQL Engine | `PostgreSQL 18.6` (`C:\Program Files\PostgreSQL\18\bin`), ephemeral `initdb` cluster on `127.0.0.1:<random-port>` |
| EF Core Migration Chain | `31` migrations through `20261205152119_MonthlyReportConcurrencyAndTriggerHardening` |
| Sanitized Evidence Manifest | `docs/acceptance/w06-06-rehearsal-evidence-manifest.json` (`w06-06-evidence-manifest-v4`) |

### 1.2 Execution Attestation & Auditability Boundaries

Self-reported execution evidence is **not** claimed as independently verified merely because its hashes are internally consistent. Evidence is classified explicitly:

1. **Independently Recalculable (from committed manifest):** All `120` measured benchmark samples (`30 × 4` series) and `12` warmup samples are recorded verbatim in `docs/acceptance/w06-06-rehearsal-evidence-manifest.json`. Any reviewer can independently recompute `min / avg / p50 / p95 / max` and confirm exact agreement (`independentlyRecalculatedMatch = true`).
2. **Source-Code Supported (directly inspectable in Git):** Fail-closed `ArtifactDir` guards, in-transaction SQL preflight `DO $$` block, bounded API process termination (`Read-BoundedLogTask`, `Stop-ApiHost`, `Start-ApiHost`), PostgreSQL lifecycle verification (`pg_ctl status`), combined primary/cleanup error reporting (`run-w06-06-rehearsal.ps1` lines `1322–1332`), and the 16 backup/restore assertions are directly inspectable in `be/scripts/w06-06/`.
3. **Author-Executed Local PostgreSQL / API Tests (local-only artifacts not committed):** The `3/3` Round 3 error-reporting tests (`E_R3_A..E_R3_C`), `1/1` fresh end-of-rehearsal cleanup verification (`E01`), fresh 7-phase rehearsal, and `16/16` backup/restore run were executed locally on the final script hash `4ba5e17e...`. The `12/12` standalone safety negative/lifecycle tests (`S01..S12`) and `2/2` API startup-failure/bounded-cleanup tests (`A01..A02`) were executed locally on the immediately preceding script hash `14120291...` (unchanged guards) and unchanged SQL hash `8e1ec847...`. Local-only logs/dumps/zips (`error-reporting-tests.json`, `safety-tests-results.json`, `perf-3y-baseline.dump`, `rehearsal-backup.dump`, `rehearsal-photos-backup.zip`, `w06-06-restore.log`, CSV/PDF binaries) are hashed in the manifest but **not committed** and cannot be inspected by reviewers from GitHub.
4. **Author-Only PDF Visual Inspection:** Vietnamese PDF font/encoding rendering was visually inspected locally by the author on uncommitted binary PDFs (`AUTHOR-REPORTED EXECUTED_PASS`); Codex could not independently inspect binary PDFs.
5. **Formal BM04 Acceptance:** **`NOT_RUN`** for `W06-06` and all `30` BM04 test cases.

### 1.3 Migration Parity Pre-Check (`EXECUTED_PASS`)

Executed `be/scripts/test-postgres-migrations.ps1` against PostgreSQL 18.6 on baseline `1e19a2ad906f5b033dd0de44ed36a706d3359302`:
- **Result:** Exit `0` — `Verified fresh and upgrade parity through 20261205152119_MonthlyReportConcurrencyAndTriggerHardening (22 -> 31 migrations). Six legacy fixture rows were preserved.`

---

## 2. Safety, Process-Lifecycle & Error-Reporting Verification (`3/3` Error-Reporting + `1/1` Final Cleanup on `4ba5e17e...`; `12/12` Standalone + `2/2` API Cleanup on Prior Unchanged Guards `14120291...`)

Counts are kept strictly separate (never conflated into a single combined count). Full per-test timestamps, sanitized commands, markers, and hashes are stored in `docs/acceptance/w06-06-rehearsal-evidence-manifest.json` (`safetyVerification`).

### 2.0 Round 3 Final Error-Reporting Verification (`3/3` — `EXECUTED_PASS` on Final Script `4ba5e17e...`)

Verified against the exact final error-reporting branches (`be/scripts/w06-06/run-w06-06-rehearsal.ps1` lines `1322–1332`, SHA-256 `4ba5e17e1610b7f3b7bd3cb729ec2eaa2e3a6b7e0d240fd8de82276a4aac2ac0`) under `$ErrorActionPreference = 'Stop'` (local-only raw log `error-reporting-tests.json`, `2,266` bytes, SHA-256 `b595779ce74dad6eb71c87f1827609f9ef3006396a5c99a5d5f32dec8563aaf2`):

| Test ID | Scenario (`$ErrorActionPreference = 'Stop'`) | Expected Behavior | Actual Exit | Observed Terminating Exception | Script SHA-256 (prefix) | Result |
|---|---|---|---:|---|---|---|
| `E_R3_A` | Primary failure only | Nonzero exit; original primary exception & stack preserved | `1` | `Simulated primary failure A` | `4ba5e17e...` | `PASS` |
| `E_R3_B` | Cleanup failure only (2 errors) | Nonzero exit; single terminating exception with all cleanup errors, no redundant `Write-Error` | `1` | `CLEANUP FAILURE(S): Primary API stop failed: timeout; PostgreSQL stop failed: exit 1` | `4ba5e17e...` | `PASS` |
| `E_R3_C` | Primary AND 3 cleanup failures | Nonzero exit; single combined terminating exception with `PRIMARY FAILURE` and ALL cleanup errors, no premature `Write-Error` termination | `1` | `PRIMARY FAILURE: Simulated primary failure C \| CLEANUP FAILURE(S): Restored API stop failed: PID alive; PostgreSQL stop failed: status 0; tmp-sql cleanup failed: access denied` | `4ba5e17e...` | `PASS` |

### 2.1 Standalone Negative & Lifecycle Safety Tests (`12/12` — `EXECUTED_PASS` on Prior Unchanged Guards `14120291...` / `8e1ec847...`)

Backed by local-only raw log `safety-tests-results.json` (`21,812` bytes, SHA-256 `8f1a8dccb930314f8ba2f22c878abd5d9f3dd7c6a2d9e99aeb9b812065486a95`). Round 3 did not modify any `ArtifactDir`, SQL preflight, or PG lifecycle guard logic.

| Test ID | Category | Safety Property Verified | Expected Exit / Rejection | Actual Exit | Observed Diagnostic / Verification | Script SHA-256 (prefix) | Result |
|---|---|---|---|---:|---|---|---|
| `S01` | P1-1 `ArtifactDir` | Reject existing non-empty `ArtifactDir` & preserve `sentinel.txt` | Nonzero (`already exists`) + sentinel unchanged | `1` | `ArtifactDir already exists`; `sentinel.txt` SHA-256 unchanged | `14120291...` | `PASS` |
| `S02` | P1-1 `ArtifactDir` | Reject existing empty `ArtifactDir` | Nonzero (`already exists`) | `1` | `ArtifactDir already exists` | `14120291...` | `PASS` |
| `S03` | P1-1 `ArtifactDir` | Reject filesystem root (`D:\`) | Nonzero (`filesystem root`) | `1` | `Refusing ArtifactDir at filesystem root: 'D:\'` | `14120291...` | `PASS` |
| `S04` | P1-1 `ArtifactDir` | Reject repository/worktree root | Nonzero (`repository\|worktree`) | `1` | `Refusing ArtifactDir overlapping repository/worktree` | `14120291...` | `PASS` |
| `S05` | P1-1 `ArtifactDir` | Reject subdirectory inside repository/worktree | Nonzero (`repository\|worktree`) | `1` | `Refusing ArtifactDir overlapping repository/worktree` | `14120291...` | `PASS` |
| `S06` | P1-1 `ArtifactDir` | Reject junction/reparse-point ancestor (`mklink /J`) | Nonzero (`reparse\|junction`) | `1` | `Refusing ArtifactDir with symlink/junction/reparse-point in ancestor path` | `14120291...` | `PASS` |
| `S07` | P1-2 SQL Preflight | Reject wrong DB (`postgres != mealtrace_perf_3y`) | `psql` exit `3` (`W06-06 PREFLIGHT ABORT`) | `3` | `ERROR: W06-06 PREFLIGHT ABORT: Refusing to seed database "postgres"` | `8e1ec847...` | `PASS` |
| `S08` | P1-2 SQL Preflight | Reject non-`127.0.0.1` server addr (IPv6 `::1`) | `psql` exit `3` (`W06-06 PREFLIGHT ABORT`) | `3` | `ERROR: W06-06 PREFLIGHT ABORT: Refusing non-loopback or socket connection (inet_server_addr=::1)` | `8e1ec847...` | `PASS` |
| `S09` | P1-2 SQL Preflight | Reject wrong user (`other_user != mealtrace_w0606`) | `psql` exit `3` (`W06-06 PREFLIGHT ABORT`) | `3` | `ERROR: W06-06 PREFLIGHT ABORT: Refusing database user "other_user"` | `8e1ec847...` | `PASS` |
| `S10` | P1-2 SQL Preflight | Reject mismatched per-run DB ownership sentinel | `psql` exit `3` (`W06-06 PREFLIGHT ABORT`) | `3` | `ERROR: W06-06 PREFLIGHT ABORT: Database ownership sentinel mismatch on "mealtrace_perf_3y"` | `8e1ec847...` | `PASS` |
| `S11` | P1-3 PG Lifecycle | Running disposable PG 18.6 stops cleanly & verifies `status=3` | `statusBefore=0`, `stopExit=0`, `statusAfter=3` | `0` | `statusBefore=0; stopExit=0; statusAfter=3 (pg_ctl: no server running)` | `14120291...` | `PASS` |
| `S12` | P1-3 PG Lifecycle | Corrupt/stale `postmaster.pid` surfaces observable nonzero stop | Nonzero stop exit, no blind PID kill | `1` | `pg_ctl: could not send stop signal (PID: 999999): No such process` | `14120291...` | `PASS` |

### 2.2 API Process Startup-Failure & Bounded Cleanup Tests (`2/2` — `EXECUTED_PASS`)

Implemented in `be/scripts/w06-06/run-w06-06-rehearsal.ps1` (`Read-BoundedLogTask`, `Stop-ApiHost`, `Start-ApiHost`):
- Ownership-safe termination strictly on the script-created `System.Diagnostics.Process` object (never kills unrelated `dotnet.exe` or unverified PIDs).
- Bounded `WaitForExit($ExitTimeoutMs)` checking both returned boolean and `HasExited`, surfacing any `Kill()` or `WaitForExit` failure rather than swallowing it.
- Bounded `Task.Wait($LogTimeoutMs)` for stdout/stderr readers (no unbounded `GetAwaiter().GetResult()`, `.Wait()`, or `.Result`).
- Full `try/catch/finally` coverage immediately after `Process.Start()` so startup exceptions or readiness timeouts clean up the owned process and report primary and cleanup failures independently.

| Test ID | Scenario | Expected Behavior | Observed Result & Verified PID Exit | Result |
|---|---|---|---|---|
| `A01` | `Start-ApiHost` with invalid/non-existent DLL path (`StartupAttempts=3, PollIntervalMs=200, ExitTimeoutMs=5000, LogTimeoutMs=2000`) | Throws startup failure with PID, bounded duration, stderr log captured, exact owned PID exited | Threw `MealTrace.Api (PID 24952) failed to start on port 59991 (process exited early with code 1)` in `2,627 ms`; verified `PID=24952 stillAlive=False`; `a01-stderr.log` preserved | `PASS` |
| `A02` | `Start-ApiHost` with real `MealTrace.Api.dll` pointed at unreachable DB port (`StartupAttempts=3, PollIntervalMs=200, ExitTimeoutMs=5000, LogTimeoutMs=2000`) | Throws startup failure with PID, bounded `Stop-ApiHost` cleanup & log flush, exact owned PID exited | Threw `MealTrace.Api (PID 17224) failed to start on port 58140 (process exited early with code -532462766)` in `2,245 ms`; verified `PID=17224 stillAlive=False`; stdout/stderr logs flushed | `PASS` |

### 2.3 End-of-Rehearsal Cleanup Verification (`1/1` — `EXECUTED_PASS` on Final Script `4ba5e17e...`)

- **`E01` (Run `eb4075c7cdd447a290b9f1d752510952`):** Rehearsal exited `0`; primary API host `PID 14184` stopped cleanly (`Exited=True`); restored API host `PID 13184` stopped cleanly (`Exited=True`); `mealtrace_restore_verify` dropped; `photos-restored` and `tmp-sql` removed after ownership + reparse-point checks; ephemeral PG 18.6 cluster stopped and verified via `pg_ctl status` (exit `3`: `no server running`).

---

## 3. Three-Year Synthetic Dataset (`EXECUTED_PASS`)

Generated deterministically via `be/scripts/w06-06/seed-3year-dataset.sql` (`8e1ec847...`) using `md5('mt3y:...')` UUIDs and realistic Vietnamese preschool domain data, followed by real API workflows in `run-w06-06-rehearsal.ps1` (`4ba5e17e...`):

### 3.1 Generation Parameters & Scale (Fresh Run `eb4075c7cdd447a290b9f1d752510952`)

| Parameter | Value |
|---|---|
| Academic Years | `2024-2025`, `2025-2026`, `2026-2027` (3 years) |
| Classes / Year | `10` Vietnamese classes/year (`30` total: `Lớp Mầm/Chồi/Lá`) |
| Distinct Students | `500` (`300` active/year; `930` enrollment history rows incl. `30` mid-year transfers) |
| School Days / Year | `200` weekdays/year (`600` total school days) |
| Meals / Day | `3` (`Breakfast`, `Lunch`, `Snack` = `1,800` `MealDays`) |
| Serving Graph Density | `2` dishes/serving × `2` ingredient uses/dish × `2` split source allocations/use (60/40) |
| Seed Duration | `14.45 s` (incl. P1-2 SQL preflight + `ANALYZE`) |
| Total Counted Rows | **`343,753`** |
| PostgreSQL Database Size | **`98,621,119` bytes (~94.1 MB)** |
| Clean Baseline Dump (`perf-3y-baseline.dump`) | `18,223,238` bytes, SHA-256 `1e36c3d3c352920905676857e49d34aa034bac54c02cb9759af54d398903b64e` (local-only in scratch, not committed) |
| Referential Integrity | All FK constraints enforced by PostgreSQL 18.6; zero invalid FKs, zero duplicate IDs, consistent historical revisions |

### 3.2 Per-Table Row Counts (Baseline Snapshot Before Benchmark Writes)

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

## 4. NFR-06 Performance Benchmark Results & Methodology (`EXECUTED_PASS` — Rehearsal Only)

### 4.1 Methodology

- **Target Host:** Local `Release` `MealTrace.Api` connected to the 343,753-row ephemeral PostgreSQL 18.6 database on `127.0.0.1`.
- **Protocol:** Concurrency `1`; **`3` warmup requests** (recorded separately, excluded from summary percentiles) followed by **`30` measured requests**; **`0` retries**; all status codes and per-request durations recorded verbatim in `docs/acceptance/w06-06-rehearsal-evidence-manifest.json` and independently recalculated (`independentlyRecalculatedMatch = true` across all 4 series).
- **Read vs Write Separation:**
  - **A / A2 (Read-only, Class Register / Portions, NFR-06 target `<= 5,000 ms`):** `GET /api/classes/{classId}/students` and `GET /api/meal-days/{mealDayId}/portions` as authenticated `TEACHER`.
  - **B (Read-only, Monthly Report Preview, NFR-06 target `<= 10,000 ms`):** `POST /api/report-drafts/preview` (1-month scope: **`2026-09-01`..`2026-09-30`**, September 2026, `Lớp Mầm 1`, 3 meals/day: `Breakfast`, `Lunch`, `Snack`) as authenticated `ADMIN`.
  - **C (Write, Draft Creation, NFR-06 target `<= 10,000 ms`):** `POST /api/admin/reports/drafts` with a **unique `clientRequestId` UUID per request** across **33 disjoint non-overlapping 1-month class scopes** (3 warmup + 30 measured), verifying `MonthlyReports` row growth = `33` (`1 -> 34`) with zero idempotency replays and zero `409`/`422` conflicts.
- **Governance Caveat:** The 30-request/p95 statistical protocol is **proposed** and still requires reviewer sign-off before formal BM04 acceptance.

### 4.2 Measured Summary — Fresh Run (`2026-12-07T03:33:00Z`, 30 Measured Requests Each, 0 Retries, 0 Failures)

| Series | Endpoint, Scope & Mode | Target | Warmup (3 reqs, ms) | Status Counts | Min (ms) | Avg (ms) | p50 (ms) | p95 (ms) | Max (ms) | Failures / 409 / 422 | Rehearsal Verdict |
|---|---|---:|---|---|---:|---:|---:|---:|---:|---:|---|
| **A** | `GET /api/classes/{id}/students` (Read-only) | `<= 5000 ms` | `44.11, 12.33, 5.00` | `200: 30` | `4.613` | `5.238` | `5.214` | `5.753` | `6.968` | `0 / 0 / 0` | `EXECUTED_PASS` |
| **A2** | `GET /api/meal-days/{id}/portions` (Read-only) | `<= 5000 ms` | `60.39, 11.54, 8.49` | `200: 30` | `4.642` | `5.930` | `5.789` | `7.381` | `8.030` | `0 / 0 / 0` | `EXECUTED_PASS` |
| **B** | `POST /api/report-drafts/preview` (`2026-09-01`..`2026-09-30`, Read-only) | `<= 10000 ms` | `60.12, 39.27, 38.91` | `200: 30` | `33.193` | `45.519` | `44.643` | `57.539` | `62.120` | `0 / 0 / 0` | `EXECUTED_PASS` |
| **C** | `POST /api/admin/reports/drafts` (Write, unique `clientRequestId`) | `<= 10000 ms` | `77.36, 74.13, 87.87` | `201: 30` | `61.943` | `75.680` | `73.676` | `94.967` | `98.995` | `0 / 0 / 0` | `EXECUTED_PASS` |

> [!NOTE]
> Even **max** latency on the heaviest write operation (`98.995 ms`) is ~101× faster than the `10,000 ms` NFR-06 ceiling on local loopback PostgreSQL 18.6. Formal Staging measurements will add WAN/TLS network RTT and shared cloud DB contention, so local latency proves query/index/app-layer headroom rather than Staging SLA compliance.

---

## 5. Vietnamese PDF Evidence (Separated Categories)

Two genuine monthly PDFs were generated from the live `MealTrace.Api` `MonthlyReportPdfExport` writer (PdfSharp + embedded `MealTrace.Api.Fonts.NotoSans-Regular.ttf`) using synthetic Vietnamese data for `2026-10-01`..`2026-10-31` (`Lớp Mầm 1`, 22 school days × 3 meals = 66 meal servings):

1. **`sample-vn-as-approved.pdf`** (local-only in scratch, not committed; **50 pages**, `144,133` bytes, SHA-256 `ead1c90d312c651b746b12e15a2ed9549fc9d245b5bd1af2c601f1941258ae87`):
   - Report ID `4ebf5595-6bb9-4bb5-b3ad-85413e743975`, `ApprovedHash = 5373babff9d67b39a4c86b23a4930d0ad46ed647d376755e81c1af8fad9f813b`.
   - Inspector export endpoint verified: `SupplierContact` redacted (`inspectorRedactedOk = true`), `Cache-Control: no-store, private`, `X-Content-Type-Options: nosniff`.
2. **`sample-vn-recomputed.pdf`** (local-only in scratch, not committed; **59 pages**, `155,867` bytes, SHA-256 `7c73b1f23d13be2d2149565737bb4e6def42a1862a0a2cab0305bcaef8eefc18`):
   - Recomputed artifact `A1 = 09c7425b-cc1d-4347-97d2-ba4a5c7426b9` generated **only after** a valid post-approval data correction (`Trứng gà ta` `+10 kcal/100g` and `HTX Nông sản Hữu cơ Đà Lạt` legal name revision).

### 5.1 Independent PDF Evaluation Categories

| Category | Verdict | Provenance & Basis |
|---|---|---|
| **A. Vietnamese font & encoding** | **`AUTHOR-REPORTED EXECUTED_PASS`** | Author visual inspection of rendered pages from uncommitted binary PDFs confirmed embedded `NotoSans-Regular` subset renders Vietnamese diacritics cleanly with zero tofu (`□`) or `?`. **Independent review caveat:** Because binary PDFs are not committed to Git, Codex could not independently inspect their visual appearance; visual verification remains author-reported. |
| **B. Report metadata, hashes, source lineage & recomputed comparison** | **`EXECUTED_PASS`** | Backed by live API responses, CSV/PDF export SHA-256 manifest checks (`sample-vn-as-approved.csv` `832,516` bytes, SHA-256 `a51a6dca...`), Inspector redaction header checks, and deterministic recomputed delta (`+1,958.0 kcal` = `+10 kcal/100g × 890g edible/day × 22 days`), with `NUTRIENT_VERSION`, `SUPPLIER_REVISION`, and `SUPPLIER_NAME` diffs and 60/40 split source trace (`LO-2610-*`). |
| **C. PDF usability & readability** | **`NEEDS_UX_IMPROVEMENT / NOT_FORMALLY_ACCEPTED`** | Overall PDF usability is **not** claimed as `PASS`. See explicit layout/readability findings in §5.2 below. No production PDF rendering code was modified in this PR. |

### 5.2 PDF Usability / Readability Findings & Follow-Up (Retained Explicitly)

1. **Document length:** A single class × 1 month spans **50 pages** (`as-approved`) and **59 pages** (`recomputed`).
2. **No repeated headers or page numbers:** Pages lack repeating report title/period headers and `Page X of Y` footers.
3. **Mid-block page breaks:** Multi-line meal serving and source-allocation blocks can split across page boundaries.
4. **Raw GUID display:** `Classes`, `Approved by`, `Recomputed by`, `serving`, `Input`, `Source`, and revision fields display raw GUIDs.
5. **Excessively long decimal formatting:** Numeric weights and contributions print unstripped trailing zeros (e.g., `169.95000000000g`).
6. **Plain text-flow layout (no bordered tables):** `MonthlyReportPdfExport.cs` writes sequential wrapped 9pt lines on A4 portrait rather than structured tables.

- **Follow-Up Disposition:** Tracked as a **separate PDF UX improvement follow-up** without falsely labeling it a production functional defect (no formal PDF UX threshold is currently defined in the functional contract).

---

## 6. Consistent Quiesced Backup & Restore Rehearsal (`EXECUTED_PASS` — 16/16 Assertions)

Executed on the isolated local PostgreSQL 18.6 cluster and isolated `LocalPhotoStorage` directory (zero shared infrastructure touched):

1. **Write-Quiesced Recovery Point:** Stopped primary `MealTrace.Api` host (`PID 14184`, `Exited=True`, zero active writers).
2. **Paired Backup:** Captured `pg_dump -Fc` (`rehearsal-backup.dump`, `21,881,286` bytes, SHA-256 `d1a34e61d62488198a79e4cf34d35e76b7378cf47b4b846162d8f93b9af7ae4a`) and `Compress-Archive` of `photos-primary` (`rehearsal-photos-backup.zip`, `62,303` bytes, SHA-256 `4e83fd65c0acd46da8da06eeac26a0c8cf5b8866429ef3bde6bd09ff00344d86`) together.
3. **Isolated Restore:** Restored to a **different** disposable database (`mealtrace_restore_verify`) via `pg_restore` and a **different** photo root (`photos-restored`), then booted a fresh `MealTrace.Api` instance against the restored target.
4. **Post-Restore Verification — Exact 16/16 Individually Evaluated Assertions (`allChecksPassed = true`):**

| # | Assertion Key (`w06-06-restore.json`) | Expected | Observed | Status |
|---:|---|---|---|---|
| 1 | `01_migrationsCountEquals31` | `31` | `31` | `EXECUTED_PASS` |
| 2 | `02_approvedHashMatchesPreBackup` | `5373babf...` (`true`) | `5373babf...` (`true`) | `EXECUTED_PASS` |
| 3 | `03_csvExportStatus200` | `200` | `200` | `EXECUTED_PASS` |
| 4 | `04_csvExportSha256MatchesPreBackup` | `a51a6dca...` (`true`) | `a51a6dca...` (`true`) | `EXECUTED_PASS` |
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

5. **Cleanup:** Stopped restored API (`PID 13184`, `Exited=True`), dropped `mealtrace_restore_verify`, removed `photos-restored` and `tmp-sql`, and verified PG 18.6 cluster shutdown via `pg_ctl status` (exit `3`). Local-only restore log `w06-06-restore.log` (`1,785` bytes, SHA-256 `341edb6b46b1c0d658b8f4f3a462b7b5ba660e10c3cf5928733e2bfbed44b217`).

---

## 7. Execution Status Matrix & Verdict

| Workstream / Item | Status | Attestation Class |
|---|---|---|
| Hardened rehearsal scripts (`be/scripts/w06-06/`) | `IMPLEMENTED` | Source-code supported (Git blob SHA-256 verified) |
| Round 3 error-reporting tests (`E_R3_A`..`E_R3_C`, final hash `4ba5e17e...`) | `EXECUTED_PASS` (`3/3`) | Author-executed local (`$ErrorActionPreference = 'Stop'`) |
| End-of-rehearsal cleanup verification (`E01`, final hash `4ba5e17e...`) | `EXECUTED_PASS` (`1/1`) | Author-executed local (`PID 14184`, `PID 13184`, `pg_ctl status=3`) |
| Standalone negative/lifecycle safety tests (`S01`..`S12`, prior hash `14120291...` / `8e1ec847...`) | `EXECUTED_PASS` (`12/12`) | Author-executed local (unchanged guards; full per-test records in manifest) |
| API startup-failure & bounded cleanup tests (`A01`..`A02`, prior hash `14120291...`) | `EXECUTED_PASS` (`2/2`) | Author-executed local (unchanged guards; exact PID exit verified) |
| 31-migration parity (`test-postgres-migrations.ps1`) | `EXECUTED_PASS` | Author-executed local (`22 -> 31`) |
| 3-year dataset (`343,753` rows, ~94.1 MB) on disposable PG 18.6 | `EXECUTED_PASS` | Author-executed local |
| NFR-06 local benchmark A/A2/B/C (30 measured each, B=`2026-09-01`..`2026-09-30`) | `EXECUTED_PASS` | Independently recalculable from manifest (`120` samples) |
| Vietnamese PDF — A. Font & encoding | `AUTHOR-REPORTED EXECUTED_PASS` | Author-only visual inspection (binary PDFs not committed) |
| Vietnamese PDF — B. Metadata, hashes, lineage & comparison | `EXECUTED_PASS` | Author-executed API + manifest hashes |
| Vietnamese PDF — C. Usability & readability | `NEEDS_UX_IMPROVEMENT / NOT_FORMALLY_ACCEPTED` | Separate UX follow-up logged |
| Isolated quiesced PG + `LocalPhotoStorage` backup & restore | `EXECUTED_PASS` (`16/16`) | Author-executed local (`0` bidirectional orphans) |
| Reviewer sign-off on 30-request/p95 NFR-06 methodology | `BLOCKED` | Awaits formal reviewer sign-off |
| Staging / dedicated non-shared cloud DB performance & backup/restore | `BLOCKED` | Awaits isolated Staging provisioning |
| Formal BM04 acceptance (`W06-06` and all 30 BM04 cases) | `NOT_RUN` | Remains `NOT_RUN` per governance rules |

- **W06-06 Isolated Engineering Rehearsal Verdict:** **`ENGINEERING GO (Backend Rehearsal — with Separate PDF UX Follow-Up)`**
- **Formal BM04 Acceptance Verdict:** **`NOT_RUN`** (all 30 BM04 cases remain `NOT_RUN`).
