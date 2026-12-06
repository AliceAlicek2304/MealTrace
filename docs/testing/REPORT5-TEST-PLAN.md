# MealTrace — Report 5: Software Test Plan

| Field | Value |
| --- | --- |
| **Project** | MealTrace (`FA26SE270`) — Kindergarten Meal Management, Nutrition & Traceability System |
| **Repository** | `AliceAlicek2304/MealTrace` |
| **Verified Baseline SHA** | `da2d3b3eb5d3045eeabfe99c67b63b9615bb1d11` (`origin/main`, PR #27 & PR #28 merged) |
| **Document Purpose** | Report 5 Test Plan & Execution Governance for the 30 formally committed BM04 functional test cases (`W01-01`..`W06-06`) |
| **Document Phase** | **TEST DESIGN ONLY** — Not official Review 3 / Defense 1.1 acceptance execution |
| **Formal Acceptance Status** | **All 30 formal BM04 test cases remain `NOT_RUN`** until executed on the frozen Release Candidate (RC) SHA with verified artifacts |
| **School Template Alignment** | Aligned with `Report5_Test Documentation.docx` (Record of Changes, Scope, Test Strategy, Test Plan, Test Cases, Test Reports) |
| **Governing Sources** | `SEP490_FA26SE270_BM04_Review2_Commitment_1.docx`, `Phieu_FA26SE270_V1.4.docx`, `be/scripts/bm04-evidence/mapping.json`, `docs/acceptance/REVIEW3-ACCEPTANCE-RUNBOOK.md`, `docs/acceptance/BM04-ACCEPTANCE-READINESS-AND-POLICY-DECISIONS.md`, `docs/acceptance/BE3-WF06-ACCEPTANCE-DRYRUN.md` |

---

## I. Record of Changes

| Date | A/M/D | In Charge | Change Description |
| --- | :---: | --- | --- |
| 2026-12-06 | A | Senior QA Lead / Capstone Test Documentation Engineer | Initial Report 5 Test Plan drafted against verified `origin/main` baseline `da2d3b3eb5d3045eeabfe99c67b63b9615bb1d11`, aligned with BM04 v1.4 (30 formal cases + 12 separate staging demo scripts) and Review 3 Acceptance Runbook. |
| 2026-12-07 | M | Senior QA Lead / Capstone Test Documentation Engineer | Addressed independent QA review findings (P1-1..P1-5, P2-1..P2-3): added Start/End Date columns (`TBD`) to §3.3 milestones, documented school Excel form verification note, fixed API contract details (`view=as-approved`, `W01-01` split, `W01-05` single-review, `W05-05` replay, `W06-06` conditional recomputed PDF), corrected `17/17 requiresPostgres`, and added 24-CI assertion-level audit. |

---

## 1. Scope of Testing

### 1.1 In-Scope Functional Modules & Workflows (BM04 v1.4)
Testing covers the **5 mandatory features (`M1`–`M5`)**, **23 mandatory functional requirements (`FR-01`..`FR-20`, `FR-22`..`FR-24`)**, and **6 non-functional requirements (`NFR-01`..`NFR-06`)** organized across **6 end-to-end workflows**:

| Workflow | Mandatory Feature | Core Functional Scope | Committed BM04 Cases | Separate Staging Demos |
| --- | --- | --- | :---: | :---: |
| **WF-01** | `M1` School identity & enrollment | Parent OTP signup (least-privilege `Parent`), parent–child linkage lifecycle (request/approve/reject/cancel/revoke), class-scoped Teacher RBAC, XLSX student import preview/confirm/history, Vietnamese responsive web UX. | `W01-01`..`W01-05` (**5**) | `DS-01a`, `DS-01b` (**2**) |
| **WF-02** | `M3` Menu, nutrition & source catalogue | Menu versioning lifecycle (draft/submit/reject/resubmit/publish), kcal/macro & unit/edible-ratio calculation, multi-supplier physical source entries & optimistic correction concurrency, planning ingredient estimates & CSV formula safety, school-approved age-group reference comparison. | `W02-01`..`W02-05` (**5**) | `DS-02a`, `DS-02b` (**2**) |
| **WF-03** | `M2` Meal operations & settlement | Meal-specific cutoffs (`21:00 D-1` Breakfast, `07:00 D` Lunch/Snack, UTC+7 `SchoolTime`), delayed/restarted/multi-instance automatic settlement worker, Teacher scope & Parent date-range edits preserving locked snapshots, cancelled meal exclusion, isolated controllable-clock worker recovery. | `W03-01`..`W03-04` (**4**) | `DS-03a`, `DS-03b` (**2**) |
| **WF-04** | `M2` Meal operations & settlement | Post-cutoff Teacher portion amendments & Admin approval/rejection creating versioned settlements, concurrent approval conflict (`409`), Kitchen `snapshotToken` diff/acknowledgement/retry & role isolation, latest-version aggregation (`A18->20, B10 = 30`, never `48`) & missing legacy roster safety. | `W04-01`..`W04-04` (**4**) | `DS-04a`, `DS-04b` (**2**) |
| **WF-05** | `M4` Serving, photo & guardian view | Actual serving recording with multi-receipt split allocations (`600g + 400g`), dish substitution with reason, immutable serving v2 corrections, Android durable offline photo queue, idempotent upload/replay & hash-conflict (`409`), private photo RBAC (`200`/`401`/`403`), real physical Android airplane-mode capture/kill/relaunch/sync & source-picker gap checks. | `W05-01`..`W05-06` (**6**) | `DS-05a`, `DS-05b` (**2**) |
| **WF-06** | `M5` Audit trail, reporting & history | Monthly actual nutrition report draft/approval/frozen hash immutability, multi-source lineage & Policy A missing-source gate (`422 REPORT_SOURCE_INCOMPLETE`), Option D UTC+7 historical recomputation & deltas, frozen CSV/PDF export & formula safety, Inspector scoped grant/expiry/revocation & `SupplierContact` redaction, 3-year NFR-06 performance benchmark, Vietnamese PDF visual check, and backup/restore rehearsal. | `W06-01`..`W06-06` (**6**) | `DS-06a`, `DS-06b` (**2**) |
| **Total** | **`M1`–`M5`** | **All 6 committed workflows** | **30 formal cases** | **12 demo scripts** |

### 1.2 Explicitly Out of Scope
Per BM04 §5 and Registration Form v1.4:
- Procurement, warehouse inventory accounting, supplier invoicing, or financial billing/tuition payments.
- Automatic individualized menu generation or automated allergy-safety medical decisions (`FR-21` dietary/allergy notes remain optional informational notes only).
- Live SMS telecom carrier billing integration (Staging uses documented explicit OTP transport, never mislabeled as live production SMS).
- Intraday `ServedAt` temporal recomputation (deferred to v2 per locked Team Leader Option D decision for v1.4).
- A 5th global `Inspector` staff role (architecture `LD-01` intentionally keeps 4 standard roles + scoped `InspectorGrant` / `MonthlyReportInspectorScope`).
- Running destructive tests against shared Supabase Development, Staging, Production, or Golden databases.

### 1.3 Commitment Discipline (30 Formal Cases — Not 100)
- The formal BM04 commitment is **exactly 30 functional test cases (`W01-01`..`W06-06`)**, split into **24 CI-automated**, **4 manual**, and **2 physical-device** cases.
- The **12 staging demonstration scripts (`DS-01a/b`..`DS-06a/b`)** are tracked separately and are **never** merged into or counted as formal BM04 test cases.
- Existing automated regression tests (373 backend test methods across 56 files, 97 frontend Vitest tests across 26 files, 110 mobile Flutter tests across 21 files) are inventoried separately in [`REPORT5-COVERAGE-AND-GAPS.md`](./REPORT5-COVERAGE-AND-GAPS.md) as supporting engineering coverage and are **never** renamed or inflated to claim 100 formal test cases.

---

## 2. Test Strategy

### 2.1 Testing Types

| Testing Type | Objective | Technique | Completion Criteria |
| --- | --- | --- | --- |
| **Functional & Lifecycle Testing** | Verify end-to-end business workflows, state transitions, version immutability, and calculations (`FR-01`..`FR-24`). | Equivalence partitioning, state-transition testing, boundary value analysis, independent hand-calculation cross-checks (`W02-05`). | All 30 BM04 cases executed with expected HTTP/DB/UI outcomes verified. |
| **Negative & Boundary Testing** | Verify fail-closed validation on invalid OTP, missing density/macro (`422`), exact cutoff timestamps (`21:00 D-1` / `07:00 D`), stale tokens (`409`), missing sources (`422`), and unapproved exports (`404` pending reconciliation). | Boundary timing (`cutoff - 1s`, `== cutoff`, `+ 1s`), malformed XLSX, missing-source gaps, formula-injection payloads (`=SUM(...)`). | Zero silent coercion, zero partial writes, zero unvalidated approvals. |
| **Security & Authorization Testing** | Verify RBAC across 4 roles + Inspector grants, class-level isolation, linked-parent ownership, private photo content protection, and audit/contact redaction (`NFR-03`). | Cross-class probes (`403`), unlinked/revoked parent probes (`403`), anonymous probes (`401`), privilege-escalation field injection, expired/revoked Inspector grants, `Cache-Control: no-store` & `nosniff` header checks. | 100% unauthorized attempts denied; zero secret/PII/photo leakage. |
| **Concurrency & Idempotency Testing** | Verify PostgreSQL transaction isolation, optimistic concurrency, duplicate-free settlement worker retries, and photo upload replay safety (`NFR-02`, `NFR-04`). | Parallel HTTP requests on PostgreSQL 18 (`W02-03`, `W03-02`, `W04-02`, `W05-03`, `W06-01`), repeated retries with identical/different hashes. | Exactly 1 winner (`200`/`201`) and 1 conflict (`409`), zero duplicate rows or orphan files. |
| **Offline & Device Reliability Testing** | Verify Android durable local queue across airplane mode, force-kill, relaunch, and reconnect (`NFR-04`). | Physical Android device execution with `adb logcat`, screen recording, and backend SQL/file verification (`W05-05`, `W05-06`). | Zero lost local photos/metadata; original `capturedAt` + server `receivedAt` preserved. |
| **Usability & Responsive Web Testing** | Verify natural Vietnamese UI and layout integrity across `320px`, `390px`, `768px`, and `1440px` viewports (`NFR-05`). | Manual Staging inspection in Chrome DevTools Device Toolbar (`W01-05`) and Vietnamese PDF visual pagination review (`W06-06`). | Zero horizontal overflow, zero state loss on reload, zero tofu/garbled diacritics. |
| **Performance & Recovery Testing** | Verify `NFR-06` latency targets (`register <= 5s`, `report <= 10s`) on a documented 3-year dataset and consistent PostgreSQL + `LocalPhotoStorage` backup/restore (`W06-06`). | Automated timed request protocol (read-only vs non-contaminating write separated), `test-postgres-migrations.ps1`, `pg_dump`/`pg_restore` + photo archive restore. | Latency within targets; 31/31 migrations & pre/post `ApprovedHash` match; 0 orphan photo rows. |

### 2.2 Test Levels

| Test Type | Unit | Integration (API + PG18) | System (Staging / Device / Isolated Harness) | Acceptance (BM04 RC Gate) |
| --- | :---: | :---: | :---: | :---: |
| Functional & Lifecycle | X | X | X | X |
| Negative & Boundary | X | X | X | X |
| Security & Authorization | | X | X | X |
| Concurrency & Idempotency | | X | X | X |
| Offline & Device Reliability | X | X | X | X |
| Usability & Responsive Web | | | X | X |
| Performance & Backup/Restore | | | X | X |

### 2.3 Supporting Tools

| Purpose | Tool | Provider / Source | Version / Notes |
| --- | --- | --- | --- |
| Backend Automated Testing | `xUnit` + `dotnet test` (TRX logger) | .NET / xUnit | `.NET 8.0` (`MealTrace.Api.Tests.csproj`) |
| Database Engine (CI & Isolated) | PostgreSQL 18 + EF Core 8 | PostgreSQL / Microsoft | PostgreSQL 18 (31 EF Core migrations) |
| Frontend Automated Testing | `Vitest` + React Testing Library | Vitest | `fe/package.json` (`npm test`) |
| Mobile Automated Testing | `flutter test` | Flutter SDK | `mobile/pubspec.yaml` |
| BM04 Evidence Validation | `validate.mjs` & `ci-trx-gate.mjs` | In-house (`be/scripts/bm04-evidence/`) | Node.js 24 (`validate.test.mjs`: 38 tests) |
| Migration Parity Verification | `test-postgres-migrations.ps1` | In-house (`be/scripts/`) | Verifies `0 -> 31` vs incremental upgrade |
| Manual Web & API Inspection | Chrome DevTools (Device Toolbar, Network/HAR) | Google Chrome | Viewports `320/390/768/1440` |
| Physical Android Diagnostics | `adb` (`logcat`, `am force-stop`), Android Screen Recorder | Android Platform Tools | Physical Android device (not emulator) |
| Backup & Restore | `pg_dump`, `pg_restore`, `Compress-Archive` | PostgreSQL 18 / PowerShell | Quiesced DB + `LocalPhotoStorage` pair |

---

## 3. Test Plan

### 3.1 Human Resources & Team Responsibilities

| Member | Role | Owned Workflows | Owned BM04 Cases (30) | Owned Demos (12) | Specific Testing Responsibilities |
| --- | --- | --- | --- | --- | --- |
| **Lê Phát Đạt** | FE Lead / WF-01 Owner | `WF-01` | `W01-01`..`W01-05` (4 CI, 1 Manual) | `DS-01a`, `DS-01b` | Confirm WF-01 mappings (`mapping.json`), wire FE CI job (`TKT-05`), execute `W01-05` responsive Vietnamese check & `DS-01a/b` on Staging. |
| **Hoàng Quốc Hùng** | BE1 / WF-02 Owner | `WF-02` | `W02-01`..`W02-05` (4 CI, 1 Manual) | `DS-02a`, `DS-02b` | Confirm WF-02 mappings (incl. `KitchenMenuAndEstimatePostgresTests`), obtain & seed school-approved nutrition reference data for `W02-05`, execute `W02-05` hand-calculation & `DS-02a/b`. |
| **Nguyễn Duy Nam** | BE2 / WF-03 & WF-04 Owner | `WF-03`, `WF-04` | `W03-01`..`W03-04` (3 CI, 1 Manual)<br>`W04-01`..`W04-04` (4 CI) | `DS-03a`, `DS-03b`, `DS-04a`, `DS-04b` | Confirm remaining WF-03/WF-04 mappings (`W03-01..03`, `W04-03..04`), provision isolated controllable-clock harness for `W03-04`, execute `W03-04` & `DS-03a/b`, `DS-04a/b`. |
| **Nguyễn Văn Cường** | Mobile Lead / WF-05 Owner | `WF-05` | `W05-01`..`W05-06` (4 CI, 2 Device) | `DS-05a`, `DS-05b` | Confirm WF-05 mappings, wire Flutter CI job (`TKT-05`), build RC Android APK, execute physical Android `W05-05` & `W05-06` and `DS-05a/b`. |
| **Châu Quốc Bảo** | BE3 / WF-06 & QA Gate Lead | `WF-06` | `W06-01`..`W06-06` (5 CI, 1 Manual) | `DS-06a`, `DS-06b` | Confirm WF-06 mappings after reviewer sign-offs (`404` vs `409`, Policy A, LD-01), run 3-year benchmark + Vietnamese PDF + backup/restore (`W06-06`), execute `DS-06a/b`, assemble RC pack & run `validate.mjs`. |
| **Reviewers (`TaiNT51`, `TriPT9`) & Supervisor** | Formal Acceptance Authority | All | Review & Sign-off | Witness / Sign-off | Sign off open policy/ledger decisions (`W02-05`, `W06-02`, `W06-03`, `W06-04`, `W06-05`), verify BM02 findings, issue final release authorization. |

### 3.2 Environment Requirements & Strict Separation

Four strictly isolated execution environments are required. Evidence from one environment **must never** be mislabeled as another:

| Environment | Identifier (`observations.json`) | Purpose & Assigned Cases | Strict Isolation Rules |
| --- | --- | --- | --- |
| **1. Ephemeral CI + PostgreSQL 18** | CI jobs: `backend`, `frontend`, `mobile` | **24 CI cases:** `W01-01..04`, `W02-01..04`, `W03-01..03`, `W04-01..04`, `W05-01..04`, `W06-01..05`. | Disposable loopback PostgreSQL 18 container with all 31 EF Core migrations applied (`__EFMigrationsHistory = 31`); `ci-trx-gate.mjs --min-passed 200` enforces 0 unexpected skips and 10 cross-workflow `[PostgresFact]` tests. Never connects to shared Dev/Staging/Prod/Golden DB. |
| **2. Common Staging (Web + API + PG18)** | `staging` | **3 Manual cases** (`W01-05`, `W02-05`, `W06-06` [or isolated perf DB for 3-year dataset]) + **12 Staging Demos** (`DS-01a/b`..`DS-06a/b`). | Deployed from exact frozen RC SHA, `ASPNETCORE_ENVIRONMENT=Staging`, private `PhotoStorage:RootPath`, `TimeProvider.System` (UTC+7), 100% synthetic accounts/data (`S1`–`S4`). `DS-03a` (`D_a`) and `DS-03b` (`D_b >= D_a + 2`) use independent future dates without destructive DB reset. |
| **3. Physical Android Device** | `device` (with model + OS) | **2 Device cases:** `W05-05`, `W05-06` (plus device steps in `DS-05a/b`). | Real physical Android handset (not emulator) running RC-SHA APK against Staging API, camera enabled, airplane-mode toggle + `adb shell am force-stop` + `adb logcat`. Synthetic food-only photos (zero human faces). |
| **4. Isolated Controllable-Clock Harness** | `isolated-pg18-harness` | **1 Manual case:** `W03-04` (`S2-WF03-RECOVERY`) **ONLY**. | Disposable PostgreSQL 18 (31 migrations) + RC SHA host with injected controllable `TimeProvider` and explicit `MealSettlementWorker` start/stop. **Never** modify Staging OS clock or label harness evidence as `environment: "staging"`, and **never** use `W03-04` to mark `DS-03a`/`DS-03b` as `PASSED`. |

### 3.3 Test Execution Rounds & Milestones

| Milestone Task / Round | Start Date | End Date | Target Scope | Entry Gate | Key Deliverables |
| --- | :---: | :---: | --- | --- | --- |
| **Round 0 — Test Design & Pre-RC Readiness (Current)** | `TBD (awaiting approved RC schedule)` | `TBD (awaiting approved RC schedule)` | 30-case catalog, assertion-level coverage audit, gap closure, reviewer policy sign-offs, CI wiring (`TKT-05`), owner mapping confirmation (`TKT-06`), `W03-04` harness provisioning. | Baseline `da2d3b3` verified. | Report 5 Test Plan, 30 Functional Test Cases, Execution Register (`30 NOT_RUN`), Assertion-Level Coverage & Gaps report. |
| **Wave 1 — Automated CI Suite (RC SHA)** | `TBD (awaiting approved RC schedule)` | `TBD (awaiting approved RC schedule)` | **24 CI cases** (`W01-01..04`, `W02-01..04`, `W03-01..03`, `W04-01..04`, `W05-01..04`, `W06-01..05`). | Frozen RC SHA on `main`; 24/24 mappings `"confirmed"`; FE & Mobile CI jobs active; reviewer policy sign-offs recorded. | `backend.trx`, `frontend-results.json`, `mobile-results.json` + provenance JSONs (`artifactSha256`, `checkoutSha === releaseSha`). |
| **Wave 2 — Manual, Isolated Harness & Staging Demos** | `TBD (awaiting approved RC schedule)` | `TBD (awaiting approved RC schedule)` | **3 Manual cases** (`W01-05`, `W02-05`, `W03-04`) + **12 Staging Demos** (`DS-01a/b`..`DS-06a/b`). | Wave 1 green; Staging deployed from exact RC SHA; school-approved nutrition table seeded; `W03-04` isolated harness ready; scheduled Staging cutoff windows (`D_a`, `D_b >= D_a + 2`) & authorized worker-pause capability ready for `DS-03a/b`. | Viewport screenshots, hand-calc sheet, isolated pre/post SQL & worker logs, 12 demo recordings/logs. |
| **Wave 3 — Physical Android Device Suite** | `TBD (awaiting approved RC schedule)` | `TBD (awaiting approved RC schedule)` | **2 Device cases** (`W05-05`, `W05-06`). | RC-SHA Android APK installed on physical device; `S3`/`S4` seeded; private photo storage verified. | Screen recording, `adb logcat`, captured-request replay JSONs, split/gap screenshots, auth boundary logs. |
| **Wave 4 — 3-Year Benchmark, Restore & Final Gate** | `TBD (awaiting approved RC schedule)` | `TBD (awaiting approved RC schedule)` | **1 Manual case** (`W06-06`) + offline `validate.mjs` pack verification. | Isolated 3-year PG18 dataset (`dataset-3y-manifest.json`), `perf-3y-baseline.dump`, reviewer-agreed timing statistic. | `w06-06-benchmark.json`, inspected `sample-vn-as-approved.pdf` (+ conditional recomputed PDF), `w06-06-restore.log`, `manifest.json`, `observations.json`, `runtime-defects.json`, `validate.mjs` exit `0` (`GO`). |

---

## 4. Entry Criteria, Exit Criteria & Acceptance Thresholds

### 4.1 Entry Criteria for Formal RC Acceptance Execution
1. **Frozen RC SHA:** All BE, FE, Mobile, and CI changes merged to `main` (40-character lowercase SHA recorded).
2. **Database Integrity:** 31/31 EF Core migrations applied (`__EFMigrationsHistory = 31`, `dotnet ef migrations has-pending-model-changes` clean); `test-postgres-migrations.ps1` parity passed.
3. **Mapping Confirmation (`TKT-06`):** All 24 CI cases in `be/scripts/bm04-evidence/mapping.json` have `mappingState: "confirmed"` (currently only `W04-01` and `W04-02` are confirmed; 22 remain `"unresolved"`).
4. **CI Completeness (`TKT-05`):** `backend`, `frontend` (`ci-results-v1`), and `mobile` (`ci-results-v1`) CI jobs execute on the exact RC SHA.
5. **Policy & Data Prerequisites Resolved:**
   - `W02-05`: School-approved preschool age-group nutrition reference table provided and seeded.
   - `W06-02`: Policy A (`422 REPORT_SOURCE_INCOMPLETE`) signed off by reviewers.
   - `W06-03`: Locked Option D (`SchoolTime` UTC+7) acknowledged by reviewers.
   - `W06-04`: Unapproved export `404` (actual API) vs `409` (P3 §7 ledger) reconciled and signed off by reviewers.
   - `W06-05`: `LD-01` scoped-grant Inspector model signed off by reviewers.
   - `W03-04`: Isolated controllable-clock PG18 harness provisioned.
   - `W06-06`: Documented 3-year benchmark dataset and measurement protocol confirmed.

### 4.2 Exit Criteria & BM04 Acceptance Thresholds (Enforced by `validate.mjs`)
A formal `GO` verdict (exit code `0`) requires **all 7 automated gates** plus manual reviewer authorization:
1. **`validInputs`:** All manifest, provenance, observation, and defect files pass schema, path-confinement, SHA-256 digest, and release-SHA checks (`sample: false`).
2. **`allCasesExecuted`:** **30 / 30** formal BM04 cases have valid execution evidence (zero `NOT_RUN`).
3. **`ci`:** **24 / 24** designated CI cases verified `PASSED` from RC-SHA CI artifacts (`backend.trx` + `ci-results-v1`).
4. **`overall`:** **>= 95%** of executed formal cases `PASSED` (at least 29/30; effectively 30/30 when all mandatory main paths and CI cases pass).
5. **`mandatoryMainPaths`:** **100%** of cases flagged `mandatoryMainPath: true` in `mapping.json` (21 cases) are `PASSED`.
6. **`demos`:** **12 / 12** separate staging demo scripts (**6 main** `DS-01a..06a` + **6 exception** `DS-01b..06b`) verified `PASSED` with `environment: "staging"`.
7. **`runtimeDefects`:** Complete reviewed defect disposition (`complete: true`) with **0 open Critical** and **0 open High** defects.
8. **Human Governance Gate (Outside `validate.mjs`):** BM02 self-review design findings closed and formal reviewer release authorization signed.

---

## 5. Defect Severity & Reporting Workflow

### 5.1 Severity Classification

| Severity | Definition | Release Gate Impact |
| --- | --- | --- |
| **CRITICAL** | Data corruption/overwriting of immutable history (settlements, published menus, approved reports), RBAC/privacy breach (leaking child data or private photos), privilege escalation, inability to complete a mandatory workflow (`M1`–`M5`), or backup/restore data loss. | **Blocks GO** (must be `0` open). |
| **HIGH** | Broken cutoff enforcement, incorrect kcal/macro or portion math, broken idempotency/concurrency (`409` missing or duplicates created), broken offline Android sync, or NFR-06 latency breach (`>5s` register / `>10s` report). | **Blocks GO** (must be `0` open). |
| **MEDIUM** | Non-blocking functional issue with safe workaround, minor Vietnamese UI layout glitch without data/state loss, or non-critical validation message ambiguity. | Allowed only with documented disposition & reviewer acceptance. |
| **LOW** | Cosmetic typography, minor alignment, or documentation phrasing defect with zero functional or compliance impact. | Logged for post-release backlog. |

### 5.2 Defect Lifecycle & Evidence Binding
1. **Log:** Any failure during execution is recorded with a unique `Defect ID` (e.g., `DEF-R5-001`), linked `Case ID` (`Wxx-xx`), reproduction steps, exact RC SHA, HTTP/SQL/screenshot/log evidence, and assigned severity.
2. **Triage & Fix:** Owner reproduces on an isolated branch (never hot-patching Staging in place), adds a regression test, and merges to `main`.
3. **Re-Freeze RC SHA:** Any code fix invalidates the previous RC SHA. A **new** frozen RC SHA is cut, and all affected CI/staging/device artifacts are re-collected under the new SHA.
4. **Disposition (`runtime-defects.json`):** Before final `validate.mjs` execution, export the defect tracker snapshot, record every `CRITICAL`/`HIGH` defect with `disposition: "RESOLVED"` (or verify empty array when zero exist), compute SHA-256, and have the reviewer sign `reviewedBy`.

---

## 6. Evidence Provenance & RC SHA Discipline

Per `be/scripts/bm04-evidence/README.md` and `docs/acceptance/REVIEW3-ACCEPTANCE-RUNBOOK.md` §11–§12:
- **Single RC SHA Binding:** Every CI run, staging deployment, Android APK, `manifest.json`, `observations.json`, and `runtime-defects.json` must share the exact 40-character lowercase `releaseSha`.
- **Allowed CI Triggers (`sample: false`):** Lowercase `eventName` must be `push`, `workflow_dispatch`, `release`, or `pull_request` **only if** `checkoutSha === releaseSha` and the source is **not** a synthetic `refs/pull/<n>/merge` commit. `pull_request_target`, missing, or uppercase values fail closed.
- **Cryptographic Integrity:** Every referenced artifact (TRX, adapter JSON, screenshots, videos, SQL dumps, PDFs, logs) must reside as an ordinary, non-empty, single-hard-link file inside the manifest root directory with a verified lowercase SHA-256 digest.
- **No Fabricated Evidence:** Developer local runs, dry-runs (such as `BE3-WF06-ACCEPTANCE-DRYRUN.md`), and synthetic `--sample` validator runs **never** count as formal BM04 acceptance evidence.

---

## 7. Related Report 5 Deliverables & School Excel Form Note

- **Detailed 30 Functional Test Cases:** [`docs/testing/REPORT5-FUNCTIONAL-TEST-CASES.md`](./REPORT5-FUNCTIONAL-TEST-CASES.md)
- **30-Row Execution Register (All `NOT_RUN`):** [`docs/testing/REPORT5-TEST-EXECUTION-REGISTER.csv`](./REPORT5-TEST-EXECUTION-REGISTER.csv)
- **Traceability, Assertion-Level Coverage & Gaps Analysis:** [`docs/testing/REPORT5-COVERAGE-AND-GAPS.md`](./REPORT5-COVERAGE-AND-GAPS.md)
- **School Template Excel Forms Note (`Report5_Test Documentation.docx` §4):** The university's Report 5 Word template references separate Excel workbooks for Unit Test Cases (`Report5_Unit Test.xls`) and Integration/System/Acceptance Test Cases (`Report5_Test Report.xls`). Because those original `.xls` template files are not present in the repository or local Capstone materials, this repository maintains the canonical Markdown and CSV deliverables above without generating fabricated Excel templates. Their exact sheet/column formats must be verified and mapped once the official school `.xls` originals become available.
