# MealTrace — Report 5: Requirement Traceability, Test Coverage & Gaps Analysis

- **Project:** MealTrace (`FA26SE270`) — `AliceAlicek2304/MealTrace`
- **Verified Baseline SHA:** `da2d3b3eb5d3045eeabfe99c67b63b9615bb1d11` (`origin/main`, PR #27 & PR #28 merged)
- **Formal BM04 Status:** **All 30 formal BM04 test cases (`W01-01`..`W06-06`) remain `NOT_RUN`.**
- **Purpose:** Provide full requirement traceability, automated test mapping audit, separate regression inventory, owner-grouped open dependencies, policy/reviewer blockers, and a clear separation between **Test Design Readiness** and **Formal Acceptance Readiness**.

---

## 1. 30-Case BM04 Traceability Matrix

| Case ID | WF | Owner | Mandatory Feature | FR / NFR (`Phieu_FA26SE270_V1.4` & SRS §3–§4) | Evidence Source | `requiresPostgres` | `mappingState` (`mapping.json`) | Mapped Automated Test Identities (Verified in Source) | Readiness Category |
| --- | :---: | --- | :---: | --- | :---: | :---: | :---: | --- | --- |
| **W01-01** | WF-01 | Đạt | `M1` | `FR-18`, `FR-22`, `NFR-03` | `ci` | No | `unresolved` | 2 BE (`ParentSignupTests`, `ParentSignupOtpTests`) + 1 Mobile (`parent_registration_test.dart`) | `READY_TO_RUN` *(needs confirm + Mobile CI)* |
| **W01-02** | WF-01 | Đạt | `M1` | `FR-02`, `FR-10`, `NFR-02`, `NFR-03` | `ci` | **Yes** | `unresolved` | 2 BE (`ParentLinkTests` [1 PG, 1 SQLite]) + 1 Mobile (`parent_link_test.dart`) | `READY_TO_RUN` *(needs confirm + Mobile CI)* |
| **W01-03** | WF-01 | Đạt | `M1` | `FR-01`, `FR-07`, `FR-22`, `NFR-03` | `ci` | No | `unresolved` | 1 BE (`PhaseOneHttpScopeTests`) | `READY_TO_RUN` *(confirm import 403 coverage)* |
| **W01-04** | WF-01 | Đạt | `M1` | `FR-01`, `NFR-02` | `ci` | **Yes** | `unresolved` | 2 BE (`StudentImportTests` [1 PG, 1 SQLite]) + 1 FE (`StudentImportForm.test.tsx`) | `READY_TO_RUN` *(needs confirm + FE CI)* |
| **W01-05** | WF-01 | Đạt | `M1` | `FR-01`, `FR-02`, `FR-18`, `NFR-05`, `NFR-03` | `manual` | No | `manual` | 1 FE unit lead (`ParentLinksPage.test.tsx`) — **manual Staging required** | `MANUAL_ONLY` |
| **W02-01** | WF-02 | Hùng | `M3` | `FR-05`, `FR-13`, `FR-23`, `NFR-02`, `NFR-03` | `ci` | **Yes** | `unresolved` | 2 BE (`KitchenMenuAndEstimatePostgresTests` [PG], `KitchenBe1Tests` [Fake]) + 1 FE (`operations.test.tsx`) | `READY_TO_RUN` *(needs confirm + FE CI)* |
| **W02-02** | WF-02 | Hùng | `M3` | `FR-11`, `FR-12`, `NFR-01` | `ci` | No | `unresolved` | 3 BE (`KitchenNutritionV13Tests`) | `READY_TO_RUN` *(needs confirm)* |
| **W02-03** | WF-02 | Hùng | `M3` | `FR-11`, `FR-23`, `NFR-01`, `NFR-02` | `ci` | **Yes** | `unresolved` | 3 BE (`KitchenSourceHttpTests` [2 PG], `KitchenBe1Tests` [1 Fake]) | `READY_TO_RUN` *(needs confirm)* |
| **W02-04** | WF-02 | Hùng | `M3` | `FR-16`, `FR-14`, `FR-24`, `NFR-01`, `NFR-02` | `ci` | **Yes** | `unresolved` | 4 BE (`KitchenMenuAndEstimatePostgresTests` [1 PG], `KitchenBe1Tests` [3 Fake]) | `READY_TO_RUN` *(needs confirm)* |
| **W02-05** | WF-02 | Hùng | `M3` | `FR-12`, `FR-24`, `NFR-01` | `manual` | No | `manual` | 1 BE unit lead (`KitchenNutritionV13Tests`) — **manual Staging + school data required** | `BLOCKED_BY_REVIEW_OR_POLICY` |
| **W03-01** | WF-03 | Nam | `M2` | `FR-03`, `FR-08`, `FR-19`, `NFR-02`, `NFR-06` | `ci` | No | `unresolved` | 2 BE (`SchoolTimeTests`) | `READY_TO_RUN` *(confirm unknown mealType 400)* |
| **W03-02** | WF-03 | Nam | `M2` | `FR-03`, `FR-04`, `FR-19`, `NFR-02` | `ci` | **Yes** | `unresolved` | 2 BE (`MealSettlementWorkerTests` [SQLite], `PostgresConcurrencyTests` [PG]) | `READY_TO_RUN` *(confirm multi-instance PG)* |
| **W03-03** | WF-03 | Nam | `M2` | `FR-07`, `FR-08`, `FR-19`, `FR-22`, `NFR-02`, `NFR-03` | `ci` | No | `unresolved` | 1 BE (`MealSettlementWorkerTests.Worker_SkipsCancelledMealDay`) | `READY_TO_RUN` *(confirm 403 & range edit/cancel)* |
| **W03-04** | WF-03 | Nam | `M2` | `FR-03`, `FR-04`, `NFR-02` | `manual` | No | `manual` | *(None mapped — `tests: []`)* | `MANUAL_ONLY` *(BLOCKED_BY_TEST_INFRASTRUCTURE)* |
| **W04-01** | WF-04 | Nam | `M2` | `FR-04`, `FR-09`, `NFR-02` | `ci` | No | **`confirmed`** | 2 BE (`PortionAmendmentTests`) | `READY_TO_RUN` |
| **W04-02** | WF-04 | Nam | `M2` | `FR-04`, `FR-09`, `FR-23`, `NFR-02` | `ci` | **Yes** | **`confirmed`** | 1 BE (`PortionAmendmentTests` [PG]) | `READY_TO_RUN` |
| **W04-03** | WF-04 | Nam | `M2` | `FR-14`, `FR-22`, `NFR-02`, `NFR-03` | `ci` | **Yes** | `unresolved` | 1 BE (`KitchenSettlementRegressionTests` [PG]) + 1 Mobile (`kitchen_settlements_test.dart`) | `READY_TO_RUN` *(needs confirm + Mobile CI)* |
| **W04-04** | WF-04 | Nam | `M2` | `FR-04`, `FR-07`, `FR-14`, `NFR-01`, `NFR-02` | `ci` | **Yes** | `unresolved` | 1 BE (`KitchenSettlementRegressionTests` [PG]) | `READY_TO_RUN` *(confirm A18->20 B10=30)* |
| **W05-01** | WF-05 | Cường | `M4` | `FR-15`, `FR-23`, `NFR-01`, `NFR-02` | `ci` | **Yes** | `unresolved` | 3 BE (`ServingIntegrationTests` [2 PG], `ReportDraftMigratedPostgresTests` [1 PG]) | `READY_TO_RUN` *(needs confirm)* |
| **W05-02** | WF-05 | Cường | `M4` | `FR-17`, `NFR-04` | `ci` | No | `unresolved` | 1 Mobile (`serving_evidence_test.dart`) | `READY_TO_RUN` *(needs confirm + Mobile CI)* |
| **W05-03** | WF-05 | Cường | `M4` | `FR-17`, `NFR-02`, `NFR-04` | `ci` | **Yes** | `unresolved` | 2 BE (`PhotoEvidenceTests` [PG], `ReportDraftMigratedPostgresTests` [PG]) | `READY_TO_RUN` *(needs confirm)* |
| **W05-04** | WF-05 | Cường | `M4` | `FR-05`, `FR-20`, `FR-22`, `NFR-03` | `ci` | **Yes** | `unresolved` | 1 BE (`PhotoEvidenceTests` [PG]) | `READY_TO_RUN` *(needs confirm)* |
| **W05-05** | WF-05 | Cường | `M4` | `FR-17`, `NFR-04` | `device` | No | `manual` | *(None — physical Android device)* | `MANUAL_ONLY` *(Device)* |
| **W05-06** | WF-05 | Cường | `M4` | `FR-15`, `FR-17`, `FR-20`, `NFR-01`, `NFR-03` | `device` | No | `manual` | *(None — physical Android device)* | `MANUAL_ONLY` *(Device)* |
| **W06-01** | WF-06 | Bảo | `M5` | `FR-06`, `FR-24`, `NFR-01`, `NFR-02` | `ci` | **Yes** | `unresolved` | 2 BE (`ReportDraftMigratedPostgresTests` [2 PG]) | `READY_TO_RUN` *(dry-run PASS; needs confirm)* |
| **W06-02** | WF-06 | Bảo | `M5` | `FR-06`, `FR-15`, `FR-23`, `NFR-01` | `ci` | **Yes** | `unresolved` | 2 BE (`ReportDraftMigratedPostgresTests` [2 PG]) | `BLOCKED_BY_REVIEW_OR_POLICY` *(Policy A sign-off)* |
| **W06-03** | WF-06 | Bảo | `M5` | `FR-06`, `FR-24`, `NFR-01`, `NFR-02` | `ci` | **Yes** | `unresolved` | 1 BE (`ReportDraftMigratedPostgresTests` [PG]) | `READY_TO_RUN` *(Option D locked; reviewer ack + confirm)* |
| **W06-04** | WF-06 | Bảo | `M5` | `FR-06`, `FR-23`, `FR-24`, `NFR-01`, `NFR-02` | `ci` | **Yes** | `unresolved` | 2 BE (`ReportDraftMigratedPostgresTests` [PG], `ReportCsvWriterTests` [Fake]) | `BLOCKED_BY_REVIEW_OR_POLICY` *(404 vs 409 reconcile)* |
| **W06-05** | WF-06 | Bảo | `M5` | `FR-22`, `FR-23`, `NFR-03` | `ci` | **Yes** | `unresolved` | 3 BE (`ReportDraftMigratedPostgresTests` [PG], `KitchenVersionAuditTests` [PG], `AuditTests` [Fake]) | `BLOCKED_BY_REVIEW_OR_POLICY` *(LD-01 sign-off)* |
| **W06-06** | WF-06 | Bảo | `M5` | `FR-06`, `FR-24`, `NFR-05`, `NFR-06`, `NFR-02`, `NFR-03` | `manual` | No | `manual` | *(None — 3-year benchmark, PDF, restore)* | `NEEDS_TEST_DATA` |

### Summary of Automated Mapping Verification (`da2d3b3`)
- **Total mapped test identities in `mapping.json`:** **53** (`46` backend, `3` frontend, `4` mobile) — **53 / 53 verified present in source (`0` missing)**.
- **Cases with >= 1 existing real automated test method in source:** **26 / 30** (**all 24 CI cases** + **2 manual cases with supporting unit leads**: `W01-05` and `W02-05`).
- **Cases with `0` mapped automated tests (inherently manual/device/infra):** **4 / 30** (`W03-04` isolated harness, `W05-05` physical Android, `W05-06` physical Android, `W06-06` 3-year Staging benchmark & backup/restore).
- **PostgreSQL-required CI cases (`requiresPostgres: true`):** **16 / 16** now map at least one real `backing: "postgres"` backend test (`0` `BLOCKED_BY_TEST_GAP`).

---

## 2. Requirement Source Traceability (FR-01..FR-24 & NFR-01..NFR-06)

Sources: `docs/review-2/Phieu_FA26SE270_V1.4.docx` (approved Registration Form v1.4), `docs/review-2/SEP490_FA26SE270_BM04_Review2_Commitment_1.docx` (§3, §4, §6, §7, §8), and `Report3_Software Requirement Specification_MealTrace_DRAFT.docx` (§3.1–§3.3, §4.2).

| Requirement | Summary | Covered by BM04 Cases | Notes |
| --- | --- | --- | --- |
| `FR-01` | Academic years, classes, students, teacher assignments, enrollment history, XLSX import | `W01-03`, `W01-04`, `W01-05` | Full coverage |
| `FR-02` | Accounts, permissions, parent–child link approval/revocation | `W01-02`, `W01-05` | Full coverage |
| `FR-03` | Meal calendars, holidays, automatic cutoffs (`21:00 D-1` / `07:00 D` UTC+7) | `W03-01`, `W03-02`, `W03-04` | `W03-04` needs isolated harness |
| `FR-04` | Review settled portions; approve/reject post-cutoff adjustments preserving prior versions | `W03-02`, `W03-04`, `W04-01`, `W04-02`, `W04-04` | Full coverage |
| `FR-05` | Review & publish menus and serving photos retaining approvals/revisions/reasons | `W02-01`, `W05-04` | Full coverage |
| `FR-06` | Approve/export meal & nutrition reports; trace dishes/ingredients/suppliers; flag gaps; compare recomputed | `W06-01`, `W06-02`, `W06-03`, `W06-04`, `W06-06` | Policy A (`W06-02`) & `404/409` (`W06-04`) await reviewer sign-off |
| `FR-07` | View enrollments, expected portions & decision sources for assigned classes | `W01-03`, `W03-03`, `W04-04` | Full coverage |
| `FR-08` | Record pre-cutoff meal participation exceptions with reasons/history | `W03-01`, `W03-03` | Full coverage |
| `FR-09` | Submit post-cutoff portion adjustment requests and track outcomes | `W04-01`, `W04-02` | `mappingState: confirmed` |
| `FR-10` | Verify parent–child linkage requests within assigned classes | `W01-02` | Full coverage |
| `FR-11` | Ingredient catalogue, nutrition versions, edible ratios, multi-supplier dated source entries | `W02-02`, `W02-03` | Full coverage |
| `FR-12` | Versioned recipes, kcal/macro calculation, age-group reference comparison | `W02-02`, `W02-05` | `W02-05` needs school-approved reference dataset |
| `FR-13` | Prepare & submit daily/weekly menus retaining published versions | `W02-01` | Full coverage |
| `FR-14` | View latest settled portions/adjustments; acknowledge received settlement versions | `W02-04`, `W04-03`, `W04-04` | Full coverage |
| `FR-15` | Record actual served dishes, substitutions, ingredient quantities, split source allocations, cook/class | `W05-01`, `W05-06`, `W06-02` | Full coverage |
| `FR-16` | Estimate required ingredient quantities from published menus, recipes & settled portions | `W02-04` | Full coverage |
| `FR-17` | Offline Android serving photo capture & duplicate-free sync retaining capture/server timestamps | `W05-02`, `W05-03`, `W05-05`, `W05-06` | `W05-05`/`W05-06` require physical Android |
| `FR-18` | Parent register/sign-in & request school-verified linkage | `W01-01`, `W01-05` | Full coverage |
| `FR-19` | Parent date/range non-participation reports (auto-update before cutoff only; late reports locked) | `W03-01`, `W03-02`, `W03-03` | Full coverage |
| `FR-20` | Parent views published menus, estimated nutrition & approved serving photos for linked children only | `W05-04`, `W05-06` | Full coverage |
| `FR-21` *(Optional)* | Optional dietary/allergy notes (no automated individualized menus) | *(Optional — outside mandatory BM04 30-case commitment)* | Explicitly optional in `Phieu_FA26SE270_V1.4` |
| `FR-22` | Authentication, role-based & record-level authorization | `W01-01`, `W01-03`, `W03-03`, `W04-03`, `W05-04`, `W06-05` | `W06-05` `LD-01` awaits formal sign-off |
| `FR-23` | Audit histories & source references for report-critical operations | `W02-01`, `W02-03`, `W04-02`, `W05-01`, `W06-02`, `W06-04`, `W06-05` | Full coverage |
| `FR-24` | Preserve approved calculation results, inputs & rules for historical reproduction/comparison | `W02-04`, `W02-05`, `W06-01`, `W06-03`, `W06-04`, `W06-06` | Full coverage |
| `NFR-01` | Accuracy & reproducibility (nutrition, lineage, missing-source flagging) | `W02-02`, `W02-03`, `W02-04`, `W02-05`, `W04-04`, `W05-01`, `W05-06`, `W06-01`..`W06-04` | `W02-05` & `W06-02` gated on data/policy |
| `NFR-02` | Data integrity (UTC+7 cutoffs, immutable versions, concurrency) | `W01-02`, `W01-04`, `W02-01`, `W02-03`, `W02-04`, `W03-01`..`W03-04`, `W04-01`..`W04-04`, `W05-01`, `W05-03`, `W06-01`, `W06-03`, `W06-04`, `W06-06` | Full coverage |
| `NFR-03` | Security & privacy (RBAC, class/parent scope, private photos, redaction) | `W01-01`..`W01-03`, `W01-05`, `W02-01`, `W03-03`, `W04-03`, `W05-04`, `W05-06`, `W06-05`, `W06-06` | Full coverage |
| `NFR-04` | Offline reliability (Android durable queue, retry, no duplicates, timestamps) | `W05-02`, `W05-03`, `W05-05` | `W05-05` requires physical Android |
| `NFR-05` | Usability (Vietnamese Web/Android, responsive layouts, Vietnamese PDF) | `W01-05`, `W06-06` | Manual Staging checks |
| `NFR-06` | Performance & testability (`<=5s` register, `<=10s` report on 3-year dataset; automated cutoff tests) | `W03-01`, `W06-06` | `W06-06` needs 3-year dataset & protocol sign-off |

---

## 3. Separate Existing Regression Test Inventory (NOT Counted as Additional BM04 Cases)

> **Governance Rule:** The automated engineering tests below are reported **separately** as supporting regression coverage. They are **NEVER** renamed or added to inflate the formal 30-case BM04 commitment into 100 cases.

| Layer / Suite | Location | Test Files | Automated Test Count | Notes |
| --- | --- | :---: | :---: | --- |
| **Backend (`xUnit`, `.NET 8`)** | `be/tests/MealTrace.Api.Tests/` | **56** | **373** `[Fact]`/`[Theory]`/`[PostgresFact]` (incl. **68** `[PostgresFact]`) | Runs in `backend-ci.yml` against PostgreSQL 18 + `ci-trx-gate.mjs --min-passed 200`. |
| **Frontend (`Vitest`)** | `fe/src/**/*.test.{ts,tsx}` | **26** | **97** `it()`/`test()` cases | Exists in repo; **NOT YET wired** into `.github/workflows/backend-ci.yml` (`TKT-05`). |
| **Mobile (`Flutter test`)** | `mobile/test/*_test.dart` | **21** | **110** `test()`/`testWidgets()` cases | Exists in repo; **NOT YET wired** into `.github/workflows/backend-ci.yml` (`TKT-05`). |
| **BM04 Evidence Tooling (`node:test`)** | `be/scripts/bm04-evidence/validate.test.mjs` | **1** | **38** unit/gate tests | Verifies `validate.mjs`, `trx.mjs`, `ci-trx-gate.mjs` path confinement, provenance, PG backing rules. |
| **Migration Parity Script** | `be/scripts/test-postgres-migrations.ps1` | **1** | Parity rehearsal (`0 -> 31` vs incremental) | Verifies schema dump equality and legacy row preservation across all 31 EF Core migrations. |

---

## 4. Missing Automated Coverage & Technical Gaps

1. **Missing CI Pipeline Jobs (`TKT-05` — High Impact):**
   - `.github/workflows/backend-ci.yml` currently runs only `backend` (`dotnet test` → `backend.trx`) and `validate.test.mjs`.
   - Missing `frontend` (`vitest` → `ci-results-v1`) and `mobile` (`flutter test` → `ci-results-v1`) CI jobs block automated RC-SHA evidence for **6 CI cases**: `W01-01`, `W01-02`, `W01-04`, `W02-01`, `W04-03`, and `W05-02`.
2. **Unconfirmed Sub-Assertion Mappings (`TKT-06`):**
   - `W01-03` (Đạt): Confirm class-scoped student import `403` denial is explicitly mapped alongside `PhaseOneHttpScopeTests`.
   - `W03-01` (Nam): Confirm unknown `mealType -> 400` assertion is mapped alongside `SchoolTimeTests`.
   - `W03-03` (Nam): Confirm Teacher wrong-class `403` and Parent range edit/cancel preserving locked snapshots are mapped alongside `Worker_SkipsCancelledMealDay`.
   - `W04-04` (Nam): Confirm `A18->20, B10 => latest total 30 (not 48)` assertion is mapped alongside `PostgreSqlMissingHistoricRosterMustNotInventAddedChildren`.
   - `W06-03` & `W06-05` (Bảo): Recommended to add `MonthlyReviewBlockers_MultiDateTemporalRecompute_UtcPlus7AndExports`, `MonthlyReviewBlockers_JwtActorIdentityTwoAdmins_LocationHeadersAndInspectorScopeRules`, and `MonthlyAcceptanceDryRun_ExactRecompute100To110Over1000gAndSupplierContactRedaction` (already in source) when confirming `mapping.json`.
3. **Missing Isolated Controllable-Clock Harness (`W03-04`):**
   - Staging runs `TimeProvider.System` with no clock override. An isolated disposable PG18 harness with injected `TimeProvider` and explicit `MealSettlementWorker` start/stop is required before executing `W03-04` (`BLOCKED_BY_TEST_INFRASTRUCTURE`).
4. **Staging Worker Pause/Restart Capability (`DS-03a` / `DS-03b`):**
   - Real-time Staging demos `DS-03a` (worker restart/retry) and `DS-03b` (delayed recovery with API up while worker paused across `D_b 07:00..07:20+07:00`) require authorized Staging worker-pause/restart capability (or explicit reviewer demo disposition).

---

## 5. Open Dependencies Grouped by Owner

| Owner | Affected Cases / Demos | Open Dependencies & Required Actions |
| --- | --- | --- |
| **Lê Phát Đạt (WF-01 / FE)** | `W01-01`..`W01-05`, `DS-01a/b` | 1. Wire `frontend` Vitest job (`ci-results-v1`) into CI (`TKT-05`).<br>2. Confirm `W01-01`..`W01-04` mappings in `mapping.json` (`TKT-06`), including `W01-03` import `403`.<br>3. Document Staging OTP transport.<br>4. Execute `W01-05` (320/390/768/1440px Vietnamese responsive check) & `DS-01a/b` on RC Staging. |
| **Hoàng Quốc Hùng (WF-02 / BE1)** | `W02-01`..`W02-05`, `DS-02a/b` | 1. Confirm `W02-01`..`W02-04` mappings in `mapping.json` (`TKT-06`, including `KitchenMenuAndEstimatePostgresTests`).<br>2. Obtain **real school-approved preschool age-group nutrition reference table** from PO/school and seed Staging.<br>3. Execute `W02-05` hand-calculation & R1/R2 check + `DS-02a/b` on RC Staging. |
| **Nguyễn Duy Nam (WF-03 & WF-04 / BE2)** | `W03-01`..`W03-04`, `W04-03`, `W04-04`, `DS-03a/b`, `DS-04a/b` | 1. Confirm `W03-01`..`W03-03`, `W04-03`, `W04-04` mappings (`TKT-06`, closing sub-assertion notes).<br>2. Provision isolated controllable-clock PG18 harness and execute `W03-04` (`S2-WF03-RECOVERY`).<br>3. Arrange scheduled real-time Staging windows (`D_a`, `D_b >= D_a + 2`) & authorized worker pause/restart for `DS-03a/b`, and execute `DS-04a/b`. |
| **Nguyễn Văn Cường (WF-05 / Mobile)** | `W05-01`..`W05-06`, `DS-05a/b` | 1. Wire `mobile` Flutter test job (`ci-results-v1`) into CI (`TKT-05`).<br>2. Confirm `W05-01`..`W05-04` mappings (`TKT-06`).<br>3. Build RC-SHA Android APK and execute `W05-05` & `W05-06` + `DS-05a/b` on a **physical Android device** with `adb logcat` and screen recording. |
| **Châu Quốc Bảo (WF-06 / BE3 & QA Gate)** | `W06-01`..`W06-06`, `DS-06a/b` | 1. Present policy decision records to reviewers (`W06-02` Policy A, `W06-03` Option D, `W06-04` `404` vs `409`, `W06-05` `LD-01`).<br>2. Confirm `W06-01`..`W06-05` mappings (`TKT-06`) after sign-offs.<br>3. Provision 3-year benchmark DB (`dataset-3y-manifest.json`), run `W06-06` latency + Vietnamese PDF + consistent DB+`LocalPhotoStorage` restore rehearsal, execute `DS-06a/b`, and run `validate.mjs` on frozen RC pack. |
| **Reviewers (`TaiNT51`, `TriPT9`) & PO** | `W02-05`, `W06-02`, `W06-03`, `W06-04`, `W06-05`, `W06-06` | 1. Provide/approve preschool nutrition reference table (`W02-05`).<br>2. Sign off `W06-04` `404` vs `409` reconciliation, `W06-02` Policy A, `W06-05` `LD-01`, and acknowledge `W06-03` Option D.<br>3. Confirm proposed `W06-06` `30 requests` + `p95`/`max` NFR-06 benchmark protocol.<br>4. Review BM02 findings and grant final release authorization. |

---

## 6. Policy & Reviewer Blockers Summary

| Blocker ID | Case | Topic | Current Code / Contract Reality | Required Resolution |
| --- | :---: | --- | --- | --- |
| **POL-01** | `W02-05` | School-approved nutrition reference data | API & fail-closed comparison (`reference_missing`) implemented; real school table not yet seeded; monthly scope emits `UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE`. | PO/school supplies approved preschool table; reviewer confirms monthly scope behavior for v1.4. |
| **POL-02** | `W06-02` | Missing-source approval policy (`LD-09`) | **Policy A** implemented (`422 REPORT_SOURCE_INCOMPLETE`, `docs/monthly-report-approval-contract-v1.md`) and verified on PG 18.6. | Formal Review 3 reviewer sign-off locking Policy A. |
| **POL-03** | `W06-03` | `ValidAt` historical recomputation | **Option D** (`SchoolTime` UTC+7 day-level, `422 HISTORICAL_INPUTS_INCOMPLETE`) locked by Team Leader for v1.4; verified on PG 18.6. | Formal Review 3 acknowledgment (do not reopen; intraday `ServedAt` is v2). |
| **POL-04** | `W06-04` | Unapproved report export `404` vs `409` | Actual `MonthlyReportReadEndpoints.cs:63-94` returns **`404 Not Found`**; P3 §7 ledger cited **`409`**. | **OPEN BLOCKER:** Reviewer confirms `404` and approves updating ledger before `W06-04` mapping confirmation. |
| **POL-05** | `W06-05` | Inspector access model (`LD-01`) | 4 standard roles + scoped `InspectorGrant` / `MonthlyReportInspectorScope` + `SupplierContact` redaction implemented & verified on PG 18.6. | Formal Review 3 reviewer sign-off confirming FR-22/M5 compliance. |

---

## 7. Readiness Verdict: Test Design vs. Formal Acceptance

| Dimension | Verdict | Rationale |
| --- | :---: | --- |
| **Report 5 Test Design Readiness** | **READY (COMPLETE)** | All 30 formal BM04 test cases (`W01-01`..`W06-06`) are completely specified, step-by-step executable without guesswork, cross-checked against actual API routes/HTTP status codes/DB transitions/53 verified test identities in `origin/main` (`da2d3b3`), aligned with the Review 3 Acceptance Runbook, with all 12 staging demo scripts kept strictly separate and all 30 statuses honestly set to `NOT_RUN`. |
| **Formal BM04 Acceptance Readiness** | **NOT READY (`NOT_RUN` / `NO-GO`)** | All 30 formal BM04 cases remain `NOT_RUN` on a frozen RC SHA. Formal `GO` is blocked until: (1) `POL-01`..`POL-05` reviewer sign-offs are recorded, (2) 22 remaining `"unresolved"` CI mappings are confirmed by owners (`TKT-06`), (3) FE & Mobile CI jobs are wired (`TKT-05`), (4) `W03-04` isolated harness and `W06-06` 3-year dataset/restore are provisioned, and (5) all 4 waves execute on the frozen RC SHA and pass `validate.mjs` with exit code `0`. |
