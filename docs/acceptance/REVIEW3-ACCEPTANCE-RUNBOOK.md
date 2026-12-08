# MealTrace — Review 3 / Defense 1.1 Acceptance Execution Runbook

- **Baseline SHA:** `50de58583154721ec4b45d5b951dc31db50c2f7e` (`main`)
- **Related Policy & Readiness Matrix:** [`BM04-ACCEPTANCE-READINESS-AND-POLICY-DECISIONS.md`](./BM04-ACCEPTANCE-READINESS-AND-POLICY-DECISIONS.md)
- **Evidence Validator:** [`be/scripts/bm04-evidence/validate.mjs`](../../be/scripts/bm04-evidence/validate.mjs)
- **Important:** Do **not** run destructive test suites against shared Development / Production / Golden DB. All 30 BM04 cases remain formally `NOT_RUN` until executed on the frozen Release Candidate (RC) SHA with verified artifacts.

---

## 1. Prerequisites for Environment Readiness

Before starting Review 3 acceptance execution, verify all items below and record versions in `env-manifest.json`:

| Prerequisite | Requirement | Verification Command / Check | Owner |
| --- | --- | --- | --- |
| **Frozen RC SHA** | All BE, FE, Mobile, and CI changes merged to `main` (no unmerged branches like `cuong`). | `git rev-parse HEAD` (40-char lowercase hex) | Team Lead |
| **Shared Staging / Dev DB** | PostgreSQL 18 with all 31 EF Core migrations applied (`__EFMigrationsHistory` = 31 rows, 0 pending). | `dotnet ef migrations has-pending-model-changes` + SQL `SELECT count(*) FROM "__EFMigrationsHistory";` | Bảo |
| **Common Backend Host** | ASP.NET Core 8 API deployed from exact RC SHA, `ASPNETCORE_ENVIRONMENT=Staging`, private `PhotoStorage:RootPath` (not web-root/public), `MealSettlementWorker` enabled. | `GET /api/health` → `200 OK` (`{"status":"ok","service":"MealTrace API"}`). **Note:** `Program.cs` enables Swagger only in `Development` (do **not** rely on `/swagger/v1/swagger.json` in Staging). Verify deployed RC SHA via deployment pipeline release metadata / container image digest / build artifact checksum (or mark deploy-SHA runtime exposure as an environment prerequisite until implemented). | Nam / Bảo |
| **Integrated FE Web** | React/Vite build from exact RC SHA pointing to common Staging API URL; Vietnamese UI enabled. | Open staging web URL, verify login screen & API base URL in DevTools Network tab. | Đạt / Cường |
| **Integrated Android APK** | Release/Staging Flutter APK built from exact RC SHA installed on a **physical Android device** (not emulator) with camera + offline SQLite/file queue enabled. | Record device model, Android OS version, APK build SHA. | Cường |
| **OTP Transport (Staging)** | Explicit OTP delivery transport configured and logged (SMS/WhatsApp or documented staging test transport — never mislabel stub as live SMS). | Capture OTP delivery log/screenshot for `W01-01` / `DS-01a`. | Đạt / Nam |
| **School-Approved Nutrition Reference** | Real preschool age-group reference table (age group, nutrient, min/max, basis, official source) provided by school/PO for `W02-05`. | Verify rows exist via `GET /api/kitchen/nutrition-references`. | Hùng / PO |
| **CI Pipelines Green on RC SHA** | Backend (`backend.trx` + `ci-trx-gate.mjs`), Frontend (`ci-results-v1`), and Mobile (`ci-results-v1`) jobs all ran on `push`/`release` event for exact RC SHA (never `pull_request` merge commit). | Download artifacts + record `runId`, `runAttempt`, `source` URL, `checkoutSha`, SHA-256. | Bảo / Đạt / Cường |

---

## 2. Synthetic Test Accounts & Roles (No Real Credentials)

Provision only **synthetic** accounts on Staging (never real student/parent PII or real passwords in repo/docs). Inject passwords via secure staging secret manager or runtime env vars (`STAGING_SEED_PASSWORD`).

| Alias | Role / Grant | Scope | Synthetic Email / Phone Placeholder | Purpose |
| --- | --- | --- | --- | --- |
| **Admin A** | `Admin` | School-wide | `admin.a@staging.mealtrace.local` | Menu review/publish, amendment approval, photo review, monthly report draft/approve/recompute/export, inspector grants. |
| **Admin A2** | `Admin` | School-wide | `admin.a2@staging.mealtrace.local` | Dual-admin audit/concurrency verification (`W04-02`, `W06-01`). |
| **Kitchen K** | `KitchenStaff` | Kitchen routes | `kitchen.k@staging.mealtrace.local` | Suppliers, source entries, recipes, menu draft/submit, settlement diff/ack, ingredient estimates, serving & photo upload. |
| **Teacher TA** | `Teacher` | Assigned **Class A** only | `teacher.a@staging.mealtrace.local` | Class A roster/import, parent-link review, meal exceptions, portion amendments. Denied Class B (`403`). |
| **Teacher TB** | `Teacher` | Assigned **Class B** only | `teacher.b@staging.mealtrace.local` | Class B operations & cross-class isolation check. |
| **Parent PA** | `Parent` | Linked to **Child CA** (Class A) | `parent.a@staging.mealtrace.local` / `+84900000101` | OTP signup, link request, absence before/after cutoff, view published menu & approved serving photo of Child CA. |
| **Parent PX** | `Parent` | **Unlinked** (or revoked) | `parent.x@staging.mealtrace.local` / `+84900000102` | Negative authorization checks (`403` on Child CA profile, menus, private photos). |
| **Inspector I** | *(No global staff role)* + `InspectorGrant` + `MonthlyReportInspectorScope` | Read-only **Class A** approved report, with server-time expiry | `inspector.i@staging.mealtrace.local` | Scoped report/trace/CSV/PDF read (`200` on Class A, `403` on Class B/expired/revoked/admin writes). |

---

## 3. Synthetic Dataset Requirements (Six Workflows + 3-Year Benchmark)

All staging seed data must be **100% synthetic** (no real children, no faces in meal photos).

### 3.1 Core Workflow Seed Pack (`S1`–`S4`)
- **S1 — Identity & Enrollment (WF-01):**
  - Academic year `2026-2027`; `Class A` (`Lớp Mầm A`, 20 enrolled children including `Child CA`, initially **unlinked** at start of `DS-01a`) and `Class B` (`Lớp Chồi B`, 10 enrolled children).
  - Valid XLSX fixture (new students) + invalid/duplicate XLSX fixture (missing required columns / duplicate code) for `W01-04`.
- **S2 — Meal Operations & Settlement (Split into four distinct fixtures so `DS-03a`, `DS-03b`, isolated `W03-04` recovery, and `WF-04` amendments never share or reuse settled `MealDays`):**
  - **`S2-WF03-STAGING-A` (REAL STAGING demo fixture for `DS-03a` — future date `D_a`, `TimeProvider.System`, NO clock overrides):**
    - Choose a **FUTURE meal date `D_a`** relative to the actual Staging execution date (never replay fixed November 2026 dates as future Staging events).
    - Three fresh **unsettled** `MealDays` on `D_a` (`Breakfast` cutoff `D_a - 1 21:00+07:00`, `Lunch` & `Snack` cutoffs `D_a 07:00+07:00`), each starting with `SettledAt IS NULL` and `0` `PortionSettlements` rows. Record exact seeded `MealDay` IDs and capture pre-run SQL (`ds-03a-pre-db.txt`) before `D_a - 1 21:00+07:00`.
    - Keep `MealSettlementWorker` running normally across genuine `21:00 D_a - 1` and `07:00 D_a` cutoffs (UTC+7); capture post-run SQL (`ds-03a-post-db.txt`) proving original `Version = 1` rows, `SettledBy = 'system'`, counts, and before-cutoff absence/exception decisions.
    - If the approved `DS-03a` scenario also requires verifying worker restart/retry on Staging, safe Staging worker-restart capability is an explicit prerequisite (currently unimplemented); do not mark `DS-03a` `PASSED` without completing all required steps.
  - **`S2-WF03-STAGING-B` (REAL STAGING demo fixture for `DS-03b` — separate future date `D_b >= D_a + 2` calendar days, `TimeProvider.System`, NO clock overrides):**
    - Choose a **different future date `D_b`** at least **2 calendar days after `D_a`** (`D_b >= D_a + 2`) with distinct `MealDay` IDs, zero reused settlement rows, and separate pre/post SQL (`ds-03b-pre-db.txt`, `ds-03b-post-db.txt`). Never reset or destructively reseed the shared Staging DB between `DS-03a` and `DS-03b`.
    - Three fresh **unsettled** `MealDays` on `D_b` (`Breakfast`, `Lunch`, `Snack`) plus a separately dated **cancelled** `MealDay` on **`D_b + 1`** (`MealType = 'Breakfast'`, `IsCancelled = true`, `CutoffAt = D_b 21:00+07:00`, `SettledAt IS NULL`), respecting `UNIQUE("Date", "MealType")`.
    - `Breakfast` on `D_b` may settle normally at `D_b - 1 21:00+07:00` (never claim `Breakfast` was delayed if it was already settled at `21:00`).
    - For delayed-recovery verification of `Lunch` and `Snack`: pause **only** the authorized Staging worker before `D_b 07:00+07:00` while keeping the Staging API reachable, submit the valid Class A → Class B transfer at actual `D_b 07:15+07:00`, resume the worker after actual `D_b 07:20+07:00`, and verify delayed `Lunch`/`Snack` settlements use the historical `07:00` membership (excluding the `07:15` transfer) with zero duplicate rows, while `D_b + 1` cancelled `Breakfast` remains unsettled after `D_b 21:00+07:00`.
    - If authorized Staging worker pause/restart is unavailable, `DS-03b` remains **`BLOCKED` / `NOT_RUN`** (do not invent an API, modify shared worker settings, or perform an unsafe pause).
  - **`S2-WF03-RECOVERY` (ISOLATED recovery fixture for `W03-04` ONLY — disposable PostgreSQL 18 + controllable `TimeProvider` + isolated worker start/stop):**
    - Fixed deterministic dates acceptable: active `MealDays` on `D = 2026-11-19` (`Breakfast` cutoff `2026-11-18 21:00+07:00`, `Lunch` & `Snack` cutoffs `2026-11-19 07:00+07:00`) starting unsettled (`SettledAt IS NULL`, `0` `PortionSettlements` rows), plus cancelled `MealDay` on `D+1 = 2026-11-20` (`MealType = 'Breakfast'`, `IsCancelled = true`, `CutoffAt = 2026-11-19 21:00+07:00`, `SettledAt IS NULL`) respecting `UNIQUE("Date", "MealType")`.
    - **Strict separation:** `S2-WF03-RECOVERY` produces manual/isolated evidence for `W03-04` **only** (`kind: "manual"`, `environment: "isolated-pg18-harness"`). Never label it `environment: "staging"` and never use it as proof that `DS-03a` or `DS-03b` passed.
  - **`S2-WF04-SETTLED` (ALREADY-SETTLED fixture for `WF-04` amendments, `DS-04a/b`, and `DS-02a` estimates — separate meal date from `D_a`, `D_b`, and `D_b + 1`):**
    - Initial settled counts: `Class A = 18` (`Version = 1`), `Class B = 10` (`Version = 1`) → initial total `28`.
    - Post-cutoff amendment on Class A (`+2` → `A-v2 = 20`) → latest total `30` (never history sum `48`).
    - Never count preexisting `PortionSettlements` rows as proof of worker recovery.
- **S3 — Menu, Nutrition, Sources & Serving (WF-02, WF-05, WF-06):**
  - Ingredient `Egg` (`unit: g`, `ediblePercent: 100`, `100 kcal / 10g protein / 5g fat / 2g carb per 100g`, source label `"SYNTHETIC TEST ONLY"`).
  - Ingredient `Cooking Oil` (`unit: ml`, missing density fixture for `W02-02` negative check; valid `0.92 g/ml` fixture for conversion check).
  - Recipe `Fried Egg v1`: `1000g` egg for `20 portions` (`50g/portion` or `100g/portion` planning fixture per `W02-04`: `100g × 30 = 3000g`). Second recipe `Steamed Egg v1` for substitution check (`W05-01`).
  - Two physical suppliers & dated receipts for `Egg`:
    - `Supplier A` → `SourceEntry A` (date `D-1`, `2000g`, `ref: DN-A18`).
    - `Supplier B` → `SourceEntry B` (date `D`, `3000g`, `ref: DN-B19`).
  - Actual Serving for Class A (`20 portions`, `1000g Egg` split `600g Source A + 400g Source B`, total `1000 kcal`, `50 kcal/portion`).
  - Post-approval correction fixtures: (a) Nutrient correction `100 → 110 kcal/100g` (`+100 kcal` delta on `1000g`), (b) Supplier-only name correction (`0 kcal` delta, non-empty source diff), (c) Missing-source serving (`600g` allocated, `400g` explicit gap) for `W06-02`.
  - **Preschool Age Reference (W02-05):** Separate school-approved dataset loaded via `POST /api/admin/nutrition-references` (never mix with `"SYNTHETIC TEST ONLY"` fixture).
- **S4 — Photo Evidence & 3-Year Benchmark Dataset (WF-05, WF-06):**
  - Empty private storage root at start of `WF-05`; synthetic food-only JPEG test images (no human faces), stable `clientPhotoId` UUIDs.
  - **3-Year Performance Dataset (`W06-06`):** Separate staging DB / schema populated with 3 academic years (`2024-2025`, `2025-2026`, `2026-2027`), documenting exact counts in `dataset-3y-manifest.json` (academic years, classes, students, enrollments, meal days, settlements, servings, source entries, audit logs). Never substitute the 20-child demo seed for the 3-year benchmark.

---

## 4. Execution Sequence of All 30 BM04 Cases

Execute in **4 ordered waves** on the single frozen RC SHA:

1. **Wave 1 — Automated CI Suite (24 CI cases):**
   - Run `backend` (PG18 + `ci-trx-gate.mjs`), `frontend` (Vitest → `ci-results-v1`), and `mobile` (Flutter test → `ci-results-v1`) on exact RC SHA.
   - Covers: `W01-01..04`, `W02-01..04`, `W03-01..03`, `W04-01..04`, `W05-01..04`, `W06-01..05`.
   - Prerequisite: all 22 `unresolved` cases in `be/scripts/bm04-evidence/mapping.json` must be confirmed (`mappingState: "confirmed"`) by their respective owners **before** freezing RC SHA.
2. **Wave 2 — Manual, Isolated Harness & Staging Demo Checks (3 manual cases + 12 staging demos):**
   - `W01-05` (Đạt): Responsive Vietnamese FE check (`320/390/768/desktop`) on Staging.
   - `W02-05` (Hùng): School-approved age reference + manual hand-calculation + R1/R2 frozen comparison check on Staging.
   - `W03-04` (Nam): Isolated controllable-clock `MealSettlementWorker` shutdown/recovery harness on disposable PostgreSQL 18 (§7; `BLOCKED_BY_TEST_INFRASTRUCTURE` until provisioned — completely separate from real-time Staging demos `DS-03a/b`).
   - Execute real-time Staging demos `DS-01a/b` → `DS-06a/b` in order (WF-01 → WF-02 → WF-03 [`D_a`, then `D_b >= D_a + 2`] → WF-04 → WF-05 → WF-06).
3. **Wave 3 — Physical Android Device Suite (2 device cases):**
   - `W05-05` (Cường): Airplane-mode capture → force-kill → relaunch → reconnect → idempotent sync.
   - `W05-06` (Cường): Multi-receipt split source picker + missing-source gap + guardian photo visibility boundary.
4. **Wave 4 — 3-Year Performance, Vietnamese PDF & Restore Rehearsal (1 manual case) + Final Validator Gate:**
   - `W06-06` (Bảo): 3-year benchmark (`register <= 5s`, `report <= 10s`), Vietnamese PDF pagination check, migration upgrade + backup/restore rehearsal.
   - Assemble `manifest.json`, `observations.json`, `runtime-defects.json` and run `validate.mjs` → must exit `0` (`GO`).

---

## 5. Case-by-Case Execution Matrix (All 30 BM04 Cases)

| ID | Owner | Type | Preconditions | Execution Steps | Expected Result | Required Evidence Artifact |
| --- | --- | --- | --- | --- | --- | --- |
| **W01-01** | Đạt | CI | RC SHA CI (`backend`, `mobile`) | Run `ParentSignupTests.PublicSignupRejectsPrivilegeOrLinkFields`, `ParentSignupOtpTests.ExpiredOrDifferentPhoneCannotUseTheCode`, `parent_registration_test.dart`. | Valid OTP creates `Parent` only (no staff role/child access); invalid/expired OTP returns `400` with no user created. | `backend.trx` + `mobile-results.json` + provenance |
| **W01-02** | Đạt | CI (PG) | RC SHA CI (`backend` PG18, `mobile`) | Run `ParentLinkTests.PostgreSqlApprovalRequiresSchoolReviewBeforeChildAccess`, `DecisionsPreserveOwnershipAndEligibility`, `parent_link_test.dart`. | Pending link denied; assigned reviewer approves → Parent reads child `200`; reject/cancel/revoke keeps history and denies access. | `backend.trx` + `mobile-results.json` + provenance |
| **W01-03** | Đạt | CI | RC SHA CI (`backend`) | Run `PhaseOneHttpScopeTests.ClassesPortionsDecisionsAndExceptionWritesEnforceHttpRolesAndScope`. | Teacher Class A accessing Class B child/import returns `403` with zero out-of-scope DB writes; owned roster returns `200`. | `backend.trx` + provenance |
| **W01-04** | Đạt | CI (PG) | RC SHA CI (`backend` PG18, `frontend`) | Run `StudentImportTests.InvalidOrUnauthorizedImportsNeverWrite`, `PostgreSqlImportsOnlyChildrenWithEnrollmentAndCannotReplay`, `StudentImportForm.test.tsx`. | Invalid/duplicate XLSX shows preview errors and blocks confirm (zero partial writes); valid import creates enrollment/history and cannot replay. | `backend.trx` + `frontend-results.json` + provenance |
| **W01-05** | Đạt | Manual | Staging FE + S1 seed | Follow §8 responsive test at `320px`, `390px`, `768px`, `1440px` for parent-link review & class roster in Vietnamese. | All controls usable, Vietnamese labels intact, no layout overflow/state loss, no cross-child data leakage. | `observations.json` + 4 viewport screenshots + HAR/console log |
| **W02-01** | Hùng | CI (PG) | RC SHA CI (`backend` PG18, `frontend`) | Run `KitchenMenuAndEstimatePostgresTests.MenuLifecycleDraftSubmitRejectResubmitPublishPreservesHistoryOnPostgreSql`, `KitchenBe1Tests.MenuVersions...`, `operations.test.tsx`. | K draft/submit → A reject (reason required) → K v2 resubmit → A approve/publish `200`; post-publish v3 draft retains published v2 & full history. | `backend.trx` + `frontend-results.json` + provenance |
| **W02-02** | Hùng | CI | RC SHA CI (`backend`) | Run `KitchenNutritionV13Tests.{NutritionPerServingCoversKcalAndAllMacros,MlLinesNeedAConfirmedDensityAndAreNeverTreatedAsGrams,EdibleRatioIsAppliedOnlyToGrossWeights}`. | Independent g/ml/gross/edible fixtures match rounded kcal/macros; missing density or macro blocks publish with `422`. | `backend.trx` + provenance |
| **W02-03** | Hùng | CI (PG) | RC SHA CI (`backend` PG18) | Run `KitchenSourceHttpTests.{SimultaneousSourceCorrectionsFromTheSamePriorVersionCommitOnlyOne,AStaleSourceCorrectionConflictsAndLeavesSourceAndMenuHistoryIntactOnPostgreSql}`, `KitchenBe1Tests.OneIngredientCanHaveTwoSourcesAndCorrectionsKeepHistory`. | 2 suppliers/2 receipts for same ingredient + v2 correction keep distinct IDs & history; concurrent same-prior correction has 1 winner + 1 `409`; nutrient `SourceRef` untouched. | `backend.trx` + provenance |
| **W02-04** | Hùng | CI (PG) | RC SHA CI (`backend` PG18) | Run `KitchenMenuAndEstimatePostgresTests.IngredientEstimateUsesLatestPortionsRejectsUnpublishedAndStaleTokensAndSanitizesCsvOnPostgreSql` + `KitchenBe1Tests` estimate/CSV leads. | Published `100g × 30` portions = `3000g`; unpublished menu `422 MENU_NOT_PUBLISHED`; stale token `409 STALE_SETTLEMENT`; CSV neutralizes `=SUM(...)`; old estimate immutable after amendment. | `backend.trx` + provenance |
| **W02-05** | Hùng | Manual | Staging + school-approved preschool reference data | Seed approved age-group reference via `POST /api/admin/nutrition-references`, publish menu R1, hand-calculate kcal/macros vs reference range, supersede reference to R2, verify R1 remains As-Published while recompute shows delta. | Reference group/basis/source verified by hand-calc; R1 stays frozen As-Published after R2 correction; unknown age range never defaults to `0`. | `observations.json` + hand-calc sheet + API JSON responses + reviewer sign-off |
| **W03-01** | Nam | CI | RC SHA CI (`backend`) | Run `SchoolTimeTests.{MealSpecificCutoffCalculatesCorrectTimestampsForBreakfastAndDaytimeMeals,ParentChangeAtExactCutoffCannotRewriteDecisionBeforeCutoff}` (+ unknown `mealType` 400 check). | `21:00 D-1` (Breakfast) and `07:00 D` (Lunch/Snack) UTC+7 enforced; before cutoff accepted, exact cutoff denied; unknown meal type `400`. | `backend.trx` + provenance |
| **W03-02** | Nam | CI (PG) | RC SHA CI (`backend` PG18) | Run `MealSettlementWorkerTests.Worker_DelayedRecovery_AppliesAbsencesBeforeCutoff_AndIgnoresAbsencesAfterCutoff`, `PostgresConcurrencyTests.SimultaneousAbsencesAndSettlementsDoNotDuplicateRows`. | Delayed/restarted/concurrent worker produces exactly 1 original snapshot per class using only before-cutoff decisions. | `backend.trx` + provenance |
| **W03-03** | Nam | CI | RC SHA CI (`backend`) | Run `MealSettlementWorkerTests.Worker_SkipsCancelledMealDay` (+ scope/range assertions confirmed by Nam). | Teacher wrong class `403`; parent range edit/cancel preserves locked snapshots and updates only future open meals; cancelled meal never settles. | `backend.trx` + provenance |
| **W03-04** | Nam | Manual *(Blocked by test infra)* | Isolated controllable-clock test harness + disposable PG18 + **`S2-WF03-RECOVERY`** (unsettled) *(Staging uses `TimeProvider.System`)* | Follow §7 isolated controllable-clock harness procedure (verify pre-restart unsettled state, execute Approach A worker-only pause or Approach B deterministic DB transfer fixture, restart worker across `D` cutoffs + `D+1` cancelled cutoff). | Worker automatically creates 1 initial `Version = 1` settlement per class/meal on `D` (`SettledBy = 'system'`); `D+1` cancelled meal day never settles; zero manual `/settle` calls. | `observations.json` + pre/post SQL dumps + isolated harness worker logs |
| **W04-01** | Nam | CI | RC SHA CI (`backend`, **confirmed**) | Run `PortionAmendmentTests.{ApprovalCreatesNewVersionPreservesOriginalAndKitchenReadsAppliedTotal,RejectionKeepsCountAndStalePendingRequestCannotBeApproved}`. | Teacher amendment → Admin approve creates v2 & preserves v1; reject preserves counts and blocks stale pending approval. | `backend.trx` + provenance |
| **W04-02** | Nam | CI (PG) | RC SHA CI (`backend` PG18, **confirmed**) | Run `PortionAmendmentTests.ConcurrentApprovalsOfDifferentRequestsOnSameSourceHaveOneWinner`. | 2 concurrent approvals on same source version → 1 applied, 1 `409`, zero partial/duplicate rows. | `backend.trx` + provenance |
| **W04-03** | Nam | CI (PG) | RC SHA CI (`backend` PG18, `mobile`) | Run `KitchenSettlementRegressionTests.PostgreSqlNewSettlementVersionMustRequireFreshKitchenAcknowledgement`, `mobile/test/kitchen_settlements_test.dart`. | Amendment changes `snapshotToken` → old ack `409`, new ack `201`, retry returns same ID; Admin ack `403`; old ack retained. | `backend.trx` + `mobile-results.json` + provenance |
| **W04-04** | Nam | CI (PG) | RC SHA CI (`backend` PG18) | Run `KitchenSettlementRegressionTests.PostgreSqlMissingHistoricRosterMustNotInventAddedChildren` (+ `A18→20, B10 = 30` check confirmed by Nam). | Latest total is `30` (never history sum `48`); missing legacy roster never invents added children. | `backend.trx` + provenance |
| **W05-01** | Cường | CI (PG) | RC SHA CI (`backend` PG18) | Run `ServingIntegrationTests.{SplitAllocations_600And400_PersistAcrossScopeAndNewClient_Postgres,CorrectionVersion2_PreservesVersion1Immutably_Postgres}`, `ReportDraftMigratedPostgresTests.MigratedPublicServing_HttpV1V2AndPreview`. | `1000g` split `600/400` + substitution with reason → `201` with actor/class/session; v2 never overwrites v1. | `backend.trx` + provenance |
| **W05-02** | Cường | CI | RC SHA CI (`mobile`) | Run `mobile/test/serving_evidence_test.dart :: a lost upload response survives restart and replays the same photo`. | Durable queue file + metadata survive storage adapter re-init with `clientPhotoId`/`capturedAt` intact. | `mobile-results.json` + provenance |
| **W05-03** | Cường | CI (PG) | RC SHA CI (`backend` PG18) | Run `PhotoEvidenceTests.Acceptance1_UploadRetryOffsetClockSkewAndConcurrentRace_Postgres`, `ReportDraftMigratedPostgresTests.MigratedPublicPhoto_UploadReplayReviewAndPrivateContent`. | 3× retry after lost response returns same photo ID (`200`) with 1 stored object; same key + different hash returns `409`. | `backend.trx` + provenance |
| **W05-04** | Cường | CI (PG) | RC SHA CI (`backend` PG18) | Run `PhotoEvidenceTests.Acceptance2_ReviewAndPrivateGuardianRetrievalWithStrictAuthorization_Postgres`. | Approved + linked parent gets image bytes `200`; pending/rejected/unlinked/revoked `403`; anonymous `401`; storage object not public. | `backend.trx` + provenance |
| **W05-05** | Cường | Device | Physical Android + RC APK + Staging API | Follow §6.1 airplane-mode capture → force-stop → relaunch → reconnect → sync procedure. | Photo & metadata survive app kill; syncs once with original `capturedAt` + server `receivedAt`; local file not lost. | `observations.json` (`kind: "device"`, `device` model/OS) + screen recording + ADB/API logs |
| **W05-06** | Cường | Device | Physical Android + RC APK + S3 seed | Follow §6.2 multi-receipt source picker + missing-source gap + Parent visibility boundary check. | Split `600g + 400g` from 2 receipts persists; missing `400g` displays explicit gap; pending/rejected photo hidden from Parent PA (`403`). | `observations.json` (`kind: "device"`) + screenshots + API logs |
| **W06-01** | Bảo | CI (PG) | RC SHA CI (`backend` PG18) | Run `ReportDraftMigratedPostgresTests.{MonthlyDraft_FrozenAggregationLifecycleAndConflicts,MonthlyApproval_ValidationRbacImmutableDocumentAndCorrections}`. | Draft → approve freezes inputs/hash/totals; subsequent ingredient/supplier/serving corrections do not alter As-Approved hash/totals. | `backend.trx` + provenance |
| **W06-02** | Bảo | CI (PG) | RC SHA CI (`backend` PG18) | Run `ReportDraftMigratedPostgresTests.{MigratedPublicPreview_AuthorizationLineageSourcesAndSnapshot,MonthlyApproval_ValidationRbacImmutableDocumentAndCorrections}`. | Trace reaches serving → ingredient use → 2 dated source entries → suppliers; missing `400g` shows explicit gap and blocks approval with `422 REPORT_SOURCE_INCOMPLETE` (Policy A). | `backend.trx` + provenance |
| **W06-03** | Bảo | CI (PG) | RC SHA CI (`backend` PG18) | Run `ReportDraftMigratedPostgresTests.MonthlySlice3_RecomputeFrozenExportsAndInspectorScope`. | Nutrient `100→110` on `1000g` → delta `+100 kcal`; supplier-only correction → numeric delta `0` + source diff; As-Approved intact; mid-period `ValidAt` before approved meal date rejected with `422 HISTORICAL_INPUTS_INCOMPLETE` (Option D). | `backend.trx` + provenance |
| **W06-04** | Bảo | CI (PG) | RC SHA CI (`backend` PG18) | Run `ReportDraftMigratedPostgresTests.MonthlySlice3_RecomputeFrozenExportsAndInspectorScope`, `ReportCsvWriterTests.KeepsMaliciousSupplierNamesAndSourceReferencesInsideTheirOwnFields`. | Approved CSV/PDF return `200` with frozen figures & formula/quote/newline safety; reject/stale approval preserves history; unapproved export returns `404` (pending reviewer reconciliation vs ledger `409`). | `backend.trx` + provenance |
| **W06-05** | Bảo | CI (PG) | RC SHA CI (`backend` PG18) | Run `ReportDraftMigratedPostgresTests.MonthlySlice3_RecomputeFrozenExportsAndInspectorScope`, `KitchenVersionAuditTests.IngredientAndRecipeAuditUsesPersistedVersionsOnPostgres`, `AuditTests.ExportRangeEncodingInjectionMaskingAndNestedRedaction`. | Inspector grant/scope/expiry & wrong roles enforced; `SupplierContact` redacted; `no-store`/`nosniff` headers present; audit redaction + persisted source/recipe history intact. | `backend.trx` + provenance |
| **W06-06** | Bảo | Manual | Staging 3-year dataset + backup/restore | Follow §9 benchmark protocol (`register <= 5s`, `report <= 10s`), Vietnamese PDF check, 12-story pack & DB restore rehearsal. | Latency within NFR-06 thresholds on documented 3-year dataset; Vietnamese PDF renders cleanly without broken pagination; backup/restore preserves all 31 migrations & approved hashes. | `observations.json` + timing JSON + PDF file + `pg_restore` log + `dataset-3y-manifest.json` |

---

## 6. Manual Physical Android Test Procedure (`W05-05` & `W05-06`)

**Prerequisites:** Physical Android device (record exact Model + Android OS, e.g., `Pixel 7 / Android 14`), Staging RC APK installed, Staging API reachable over Wi-Fi/LTE, `S3` + `S4` seeded, USB debugging enabled for `adb logcat` capture.

### 6.1 `W05-05` — Offline Capture, Force-Kill, Relaunch & Idempotent Sync

**Actual photo endpoints (`EvidenceEndpoints.cs`):**
- Upload (KitchenStaff only, not Admin): `POST /api/kitchen/servings/{id}/photos` (`multipart/form-data` with `file` + `metadata` JSON) → `201 Created` on initial commit; **`200 OK`** on idempotent replay with identical `PhotoUploadResponse`.
- Kitchen/Admin metadata read by photo ID: `GET /api/kitchen/photos/{id}` (`PhotoDetailResponse`, `Cache-Control: no-store`). *(There is no `GET /api/kitchen/servings/{servingId}/photos` route.)*
- Admin review queue & private bytes: `GET /api/admin/photos?page=&pageSize=`, `GET /api/admin/photos/{id}/content`, `POST /api/admin/photos/{id}/review`.
- Parent listing & authorized private bytes: `GET /api/parent/students/{studentId}/photos?from=&to=`, `GET /api/parent/students/{studentId}/photos/{photoId}/content`.

1. Sign in as **Kitchen K** on the physical Android device; open **Class A / Lunch** serving screen.
2. Start screen recording and `adb logcat -v time | findstr /i "mealtrace flutter"` into `w05-05-adb.log`.
3. Enable **Airplane Mode** (verify both Wi-Fi and Mobile Data are OFF).
4. Capture a serving photo of a **synthetic food-only dish** (no faces). Record wall-clock time `T_capture` (UTC+7).
5. Verify UI shows item status `Đang chờ đồng bộ (Queued)` with a local thumbnail and `clientPhotoId`.
6. **Force-kill** the app (`adb shell am force-stop <package_name>` or swipe away from Android Recents + Settings → Force Stop).
7. Wait 10 seconds, then **relaunch** the app while still in Airplane Mode.
8. Verify the queued photo, thumbnail, `clientPhotoId`, and `capturedAt ≈ T_capture` are still intact (not lost).
9. Disable **Airplane Mode** and wait for automatic/manual sync to complete.
10. **Prove idempotency using actual endpoints (no nonexistent listing route):**
    - Capture the initial upload response from `POST /api/kitchen/servings/{servingId}/photos` (`201 Created` → record `photoId`, `clientPhotoId`, `capturedAt`, `receivedAt >= T_capture`).
    - Trigger a replay/retry with the same `clientPhotoId` and identical image bytes → verify HTTP **`200 OK`** returning the exact same `photoId` and `receivedAt`.
    - Fetch metadata via `GET /api/kitchen/photos/{photoId}` (`200 OK`) and list pending photos as **Admin A** via `GET /api/admin/photos` confirming exactly **1** entry for that `clientPhotoId`.
    - Confirm single storage row/object on Staging (read-only SQL `SELECT count(*) FROM "ServingPhotos" WHERE "ClientPhotoId" = '<uuid>';` = `1` and single file in `PhotoStorage:RootPath`).
11. **Capture Evidence:** Save screen recording (`w05-05-device.mp4`), `w05-05-adb.log`, and captured API responses (`w05-05-upload-and-replay.json`, `w05-05-kitchen-photo-detail.json`, `w05-05-admin-pending.json`).

### 6.2 `W05-06` — Split-Source Picker, Explicit Gap & Guardian Visibility Boundary
1. Signed in as **Kitchen K** on the physical Android device, open serving creation for **Class A / Lunch** (`Fried Egg v1`, `20 portions`, `1000g Egg`).
2. Open the source picker for `Egg`: verify both `SourceEntry A` (`Supplier A`, `DN-A18`) and `SourceEntry B` (`Supplier B`, `DN-B19`) appear as distinct dated receipts.
3. Allocate `600g` from `SourceEntry A` and `400g` from `SourceEntry B`; save serving (`201 Created`). Screenshot saved split allocation (`w05-06-split.png`).
4. Create a second test serving (e.g., `Snack` or separate dish) with `1000g Egg` allocated only `600g` from `SourceEntry A` (`400g` unallocated). Verify the UI clearly displays the **explicit missing-source gap (`400g thiếu nguồn`)** and does **not** fabricate a supplier. Screenshot (`w05-06-gap.png`).
5. Upload a serving photo via `POST /api/kitchen/servings/{servingId}/photos` (status `PENDING`). Sign in as **Parent PA** on a second session/browser: verify `GET /api/parent/students/{studentId}/photos` does **not** list it, and direct content fetch `GET /api/parent/students/{studentId}/photos/{photoId}/content` returns **`403 Forbidden`**.
6. As **Admin A**, verify preview via `GET /api/admin/photos/{photoId}/content` (`200 OK`) and reject that photo via `POST /api/admin/photos/{photoId}/review` with a reason → verify **Parent PA** still receives **`403 Forbidden`** on `/content`.
7. As **Admin A**, approve the valid photo from `W05-05` via `POST /api/admin/photos/{photoId}/review` → verify **Parent PA** sees it in `GET /api/parent/students/{studentId}/photos` and fetches private bytes via `GET /api/parent/students/{studentId}/photos/{photoId}/content` (`200 OK`, `Cache-Control: no-store, private`), while **Parent PX** (unlinked) receives **`403 Forbidden`**.
8. **Capture Evidence:** Save screenshots + HTTP status log (`w05-06-auth-boundary.json`).

---

## 7. Worker Restart & Clock-Controlled Recovery Procedure (`W03-04`)

> **Infrastructure Reality Check (`BLOCKED_BY_TEST_INFRASTRUCTURE` until isolated harness is provisioned):**
> Current DI registers `TimeProvider.System` (`DependencyInjection.cs`). **Shared Staging does NOT provide a controllable clock or worker-pause endpoint.** Do **NOT** modify the OS system clock, shared Development/Staging DB, Golden DB, or shared worker to simulate time.
>
> **Required Prerequisite:** Provision an **isolated, disposable controllable-clock test harness** running the exact RC SHA against a **disposable PostgreSQL 18 database** (31 migrations applied) with an injected controllable `TimeProvider` and explicit control over `MealSettlementWorker` start/stop. Until this harness is implemented, `W03-04` remains **`BLOCKED_BY_TEST_INFRASTRUCTURE`** (within `MANUAL_ONLY`).

### 7.1 Preconditions & Pre-Restart Unsettled State (`S2-WF03-RECOVERY`)
Seed **`S2-WF03-RECOVERY`** (distinct from the already-settled `S2-WF04-SETTLED` fixture) into the disposable PostgreSQL 18 database, recording the exact seeded `MealDay` IDs (`<id_D_breakfast>`, `<id_D_lunch>`, `<id_D_snack>`, `<id_D1_cancelled>`):
- `D = 2026-11-19`: `Breakfast` (`CutoffAt = 2026-11-18 21:00+07:00`), `Lunch` (`CutoffAt = 2026-11-19 07:00+07:00`), `Snack` (`CutoffAt = 2026-11-19 07:00+07:00`) — all active (`IsCancelled = false`) and **unsettled** (`SettledAt IS NULL`).
- `D+1 = 2026-11-20`: `Breakfast` (`CutoffAt = 2026-11-19 21:00+07:00`, `IsCancelled = true`, `SettledAt IS NULL`) — separate date avoids violating `UNIQUE("Date", "MealType")` (`MealDayConfiguration.cs:11`).

**Mandatory pre-run SQL assertion (save as `w03-04-pre-db.txt`):**
```sql
SELECT md."Id", md."Date", md."MealType", md."IsCancelled", md."CutoffAt", md."SettledAt",
       COUNT(ps."Id") AS settlement_rows
FROM "MealDays" md
LEFT JOIN "PortionSettlements" ps ON ps."MealDayId" = md."Id"
WHERE md."Id" IN ('<id_D_breakfast>', '<id_D_lunch>', '<id_D_snack>', '<id_D1_cancelled>')
GROUP BY md."Id", md."Date", md."MealType", md."IsCancelled", md."CutoffAt", md."SettledAt"
ORDER BY md."Date", md."MealType";
```
**Must confirm before proceeding:** Every row has `SettledAt IS NULL` and `settlement_rows = 0`. Never count preexisting settlement rows as proof of worker recovery.

### 7.2 Execution Steps (Choose Approach A or Approach B — Never Claim HTTP Calls While Host Is Stopped)
1. Start the isolated harness with injected clock set to `2026-11-18 20:30+07:00` (`D-1 20:30+07:00`).
2. As **Parent PA**, submit an absence for **Child CA** on `D` `Breakfast` (`200/201` — before `21:00` cutoff).
3. As **Teacher TA**, submit a valid Class A meal exception before cutoff.
4. **Pause/stop worker & record post-cutoff `07:15+07:00` transfer (pick one technically consistent mode):**
   - **Approach A (Recommended — worker-only pause/restart):** Pause/stop **only** `MealSettlementWorker` via the isolated harness while keeping the isolated API host running. Advance the injected `TimeProvider` to `2026-11-19 07:15+07:00`, submit the Class A → Class B student transfer via real HTTP `POST /api/admin/students/{id}/enrollments` (`204 No Content`), then advance the injected clock to `2026-11-19 07:20+07:00` and start `MealSettlementWorker`.
   - **Approach B (Fallback — full isolated host stop + deterministic DB transfer fixture):** Stop the entire isolated API + worker process, record stop timestamp in `w03-04-worker.log`, and update/insert a clearly labeled deterministic transfer fixture directly into the disposable PostgreSQL `Enrollments` table, strictly distinguishing calendar-day validity (`DateOnly`: `StartDate`/`EndDate`) from recording history (`DateTimeOffset`: `RecordedAt`/`EndRecordedAt`) as required by `EnrollmentQueries.OnDateAsOf` (`EnrollmentQueries.cs:11-16`) and `MealDecisionRepository.cs:106-108`:
     - **Previous Class A enrollment row (updated):** `StartDate` strictly earlier than `D` (e.g., `2026-09-01`, satisfying `CK_Enrollment_Dates: "EndDate" IS NULL OR "EndDate" > "StartDate"`), `RecordedAt < 2026-11-18 21:00:00+07:00`, `EndDate = DATE '2026-11-19'` (`D`), **`EndRecordedAt = TIMESTAMPTZ '2026-11-19 07:15:00+07:00'`**, valid `EndedByUserId` (`Admin A` GUID), and `EndReason = 'Post-cutoff transfer fixture'`.
     - **New Class B enrollment row (inserted):** `StartDate = DATE '2026-11-19'` (`D`), **`RecordedAt = TIMESTAMPTZ '2026-11-19 07:15:00+07:00'`**, `EndDate = NULL`, `EndRecordedAt = NULL`, `EndedByUserId = NULL`, valid `RecordedByUserId` (`Admin A` GUID), and `Reason = 'Post-cutoff transfer fixture'`.
     - **Constraints verified:** Respects `UNIQUE("StudentId", "StartDate")`, partial `UNIQUE("StudentId") WHERE "EndDate" IS NULL`, and `CK_Enrollment_Dates`.
     - **Temporal projection verified against `EnrollmentQueries.OnDateAsOf`:** When `MealSettlementWorker` settles `D` Lunch/Snack at `07:20+07:00`, `MealDecisionRepository` sets `asOf = min(now, CutoffAt) = 2026-11-19 07:00:00+07:00` and filters `RecordedAt < CutoffAt`. Because Class A has `EndDate = D` with `EndRecordedAt (07:15) >= CutoffAt (07:00)`, Class A remains active as of `07:00`; because Class B has `RecordedAt (07:15) > asOf (07:00)`, Class B is excluded at `07:00` and only takes effect for future meals whose cutoff is after `07:15+07:00` (or current-roster reads `EnrollmentQueries.OnDate` on `D`).
     - **Mandatory pre-worker SQL verification (save as `w03-04-pre-worker-enrollments.txt`) before restarting the isolated host:**
       ```sql
       SELECT e."Id", e."StudentId", c."Name" AS class_name,
              e."StartDate", e."EndDate", e."RecordedAt", e."EndRecordedAt",
              e."RecordedByUserId", e."EndedByUserId"
       FROM "Enrollments" e
       JOIN "Classes" c ON c."Id" = e."ClassId"
       WHERE e."StudentId" = '<transferred_student_id>'
       ORDER BY e."StartDate", e."RecordedAt";
       ```
       Confirm before starting the worker: (1) both rows exist with exact `EndRecordedAt = 07:15+07:00` on Class A and `RecordedAt = 07:15+07:00` on Class B, (2) Class A is the sole membership matching `OnDateAsOf(D, 07:00+07:00, 07:00+07:00)`, (3) Class B is the active `EndDate IS NULL` membership after `07:15+07:00`, and (4) `PortionSettlements` count for the 4 seeded `MealDays` is still `0`.
     - Restart the isolated host with injected clock set to `2026-11-19 07:20+07:00`.
     - *Boundary note for Approach B:* Approach A remains the preferred HTTP path. Approach B is an isolated database fixture proving settlement projection against the recorded transfer, and does **not** independently prove the HTTP enrollment-update workflow (covered separately by `EnrollmentTests` / WF-01). Never claim an HTTP request occurred while the host was stopped.
5. Do **not** call any manual `/settle` endpoint. Wait 1 worker polling interval (`<= 35s`) for automatic recovery on `D` (`Breakfast`, `Lunch`, `Snack`).
6. Advance the isolated harness clock to `2026-11-19 21:05+07:00` (past `D+1` cancelled `Breakfast` cutoff `2026-11-19 21:00+07:00`) and wait 1 worker polling interval (`<= 35s`) so the cancelled meal day is genuinely evaluated after its cutoff.
7. Run the **post-recovery SQL assertion (save as `w03-04-post-db.txt`):**
   ```sql
   SELECT md."Id", md."Date", md."MealType", md."IsCancelled", md."SettledAt",
          ps."ClassName", ps."Version", ps."Count", ps."SettledBy"
   FROM "MealDays" md
   LEFT JOIN "PortionSettlements" ps ON ps."MealDayId" = md."Id"
   WHERE md."Id" IN ('<id_D_breakfast>', '<id_D_lunch>', '<id_D_snack>', '<id_D1_cancelled>')
   ORDER BY md."Date", md."MealType", ps."ClassName", ps."Version";
   ```
8. **Verify:**
   - `D` (`Breakfast`, `Lunch`, `Snack`) each transitioned from `SettledAt IS NULL` / `0` rows → `SettledAt IS NOT NULL` and **exactly 1** `Version = 1` row per applicable class with `SettledBy = 'system'`.
   - Before-cutoff absence & exception are reflected; post-cutoff `07:15` transfer is excluded from `Version = 1`.
   - `D+1` cancelled `Breakfast` (`<id_D1_cancelled>`) still has `SettledAt IS NULL` and **0** `PortionSettlements` rows even after `2026-11-19 21:05+07:00`.
9. Restart the isolated worker a **second time** and re-run the SQL query to verify zero duplicate `PortionSettlements` rows are created.
10. **Capture Evidence (`observations.json` schema integrity):** Save `w03-04-pre-db.txt`, `w03-04-pre-worker-enrollments.txt` (when using Approach B), `w03-04-post-db.txt`, and `w03-04-worker.log`. Record `W03-04` in `observations.json` as a separate **manual** observation (`id: "W03-04"`, `kind: "manual"`, `environment: "isolated-pg18-harness"`). Never label isolated harness evidence `environment: "staging"` and never reuse it to mark `DS-03a` or `DS-03b` as `PASSED`.

---

## 8. Responsive FE Manual Checks (`W01-05`)

**Prerequisites:** Staging FE deployed from RC SHA, `S1` seed loaded, Chrome DevTools Device Toolbar open.

Test all **4 viewports**: `320×568` (small mobile), `390×844` (modern mobile), `768×1024` (tablet), `1440×900` (desktop).

For each viewport, execute and screenshot:
1. **Sign-in & Navigation (Vietnamese):** Log in as **Teacher TA**; verify navigation labels, buttons, and status badges are in natural Vietnamese with zero horizontal scrollbar clipping (`document.documentElement.scrollWidth <= window.innerWidth`).
2. **Class Roster (`Lớp Mầm A`):** Search `Child CA`, paginate/filter, confirm only Class A children appear (zero Class B children leaked).
3. **Parent-Link Review:** Open pending link request for `Parent PA → Child CA`, enter Vietnamese verification reason, submit approve/reject decision, reload page, and confirm persisted state does not revert or lose context.
4. **Console & Network Cleanliness:** Confirm zero uncaught JS exceptions and zero unintended `5xx` responses in DevTools Console/Network.
5. **Capture Evidence:** Save 4 viewport screenshots (`w01-05-320.png`, `w01-05-390.png`, `w01-05-768.png`, `w01-05-1440.png`) + console/HAR summary (`w01-05-notes.txt`).

---

## 9. `W06-06` — 3-Year Performance Benchmark & Backup/Restore Rehearsal Plan

### 9.1 3-Year Dataset & NFR-06 Latency Protocol
- **Approved BM04 NFR-06 Targets:** `Class register <= 5 s` and `monthly report <= 10 s` on a documented 3-year dataset ("Targets pass on stated test dataset. Automated timing in documented environment").
- **Proposed Measurement Statistic (pending school/reviewer sign-off per P3 §5 `P3-B03`):** BM04 NFR-06 does **not** prescribe `p95` or request count explicitly. The `30 requests` + `p95` / `max` reporting below is a **PROPOSED measurement methodology** to be confirmed with the reviewer/school alongside exact dataset counts, hardware specs, and concurrency; do not treat `p95` as silently replacing the approved 5s/10s targets.

1. Provision an isolated disposable PostgreSQL 18 database (`mealtrace_perf_3y`) with all 31 migrations applied, seeded with 3 academic years (`2024-2025`, `2025-2026`, `2026-2027`) — e.g., `10 classes/year`, `30 students/class`, `200 school days/year × 3 meals`, corresponding settlements, servings, source entries, and audit logs. Save a clean baseline dump (`perf-3y-baseline.dump`) and record exact `COUNT(*)` per table, concurrency level (`1` sequential or documented `N`), and host CPU/RAM/PostgreSQL version in `dataset-3y-manifest.json`.
2. **Separate read-only measurements from write/create measurements** (because `POST /api/admin/reports/drafts` is a **WRITE** endpoint returning `201 Created` that persists rows and would contaminate the DB if repeated blindly):
   - **Warmup (excluded from statistics):** 3 warmup calls per endpoint (discarded; for draft creation, delete or restore baseline before timed run).
   - **Benchmark A — Class Register (Read-only, target `<= 5.0s`):** Execute **30 authenticated requests** (proposed) against `GET /api/classes/{classId}/students` (and daily meal register read). Accepted status: `200 OK`.
   - **Benchmark B — Monthly Report Preview (Read-only, target `<= 10.0s`):** Execute **30 authenticated requests** (proposed) against `POST /api/report-drafts/preview` for a full 1-month scope on `mealtrace_perf_3y`. Accepted status: `200 OK` (zero DB writes).
   - **Benchmark C — Monthly Report Draft Create (Write, target `<= 10.0s`, non-contaminating):** Execute **30 independent creates** (proposed) against `POST /api/admin/reports/drafts` using a **fresh unique `clientRequestId` UUID** for every request (never silently reuse the same `clientRequestId` to claim 30 independent creates). To prevent 30 accumulated draft rows from distorting latency or causing conflicts:
     - Either restore `perf-3y-baseline.dump` (or clean disposable benchmark draft rows via isolated DB reset) between batches/runs, **or** use 30 distinct non-overlapping `(periodStart, periodEnd, classId)` scopes across the 3-year dataset and explicitly document the row growth in `w06-06-benchmark.json`.
     - Accepted status: **`201 Created`** only.
   - **Error / Conflict / Retry Rules:** Zero client retries during timed requests. Any `409 Conflict`, `422`, `4xx`, or `5xx` is recorded as a **protocol/run failure** (never silently dropped or counted as pass) and must be investigated before re-running on a clean baseline.
3. Report `min`, `p50`, `p95`, `max`, HTTP status counts, and dataset baseline for Benchmarks A, B, and C in `w06-06-benchmark.json`, verifying the `<= 5.0s` (class register) and `<= 10.0s` (monthly report) targets under the agreed statistic (proposed: `p95`, also reporting `max`).
4. Export an approved monthly report PDF (`GET /api/reports/{id}/pdf`) and visually inspect all pages:
   - Vietnamese diacritics render cleanly (no tofu/boxes).
   - Tables do not clip or split mid-row awkwardly across pages.
   - Frozen `ApprovedHash`, `AlgorithmVersion`, `RoundingVersion`, lineage receipts, and `RECOMPUTED` comparison table (when applicable) are all present.

### 9.2 Consistent Backup & Restore Rehearsal (PostgreSQL + `LocalPhotoStorage`)
> **Critical:** `pg_dump` backs up **only PostgreSQL rows** (including `ServingPhotos` metadata), **NOT** the physical image bytes stored under `PhotoStorage:RootPath` (`LocalPhotoStorage`). Both stores must be backed up and restored together to preserve metadata/file consistency.

1. Run `be/scripts/test-postgres-migrations.ps1` against a disposable local/staging PostgreSQL 18 instance → verify `0 → 31` parity with `30 → 31` and legacy row preservation.
2. On Staging containing an approved monthly report (`R1`, hash `H1`) and an approved serving photo (`photoId`, linked `Child CA` / `Parent PA`):
   - **Quiesce photo/report writes** during snapshot (pause staging writes or run in maintenance window so DB metadata and filesystem bytes are point-in-time consistent).
   - Capture PostgreSQL dump **and** private photo storage archive together:
     ```powershell
     pg_dump -h <staging-host> -U <user> -Fc -f staging-backup.dump <staging-db>
     Compress-Archive -Path "<PhotoStorage_RootPath>\*" -DestinationPath staging-photos-backup.zip -Force
     ```
3. Restore **both** into isolated verification targets:
   ```powershell
   createdb -h <staging-host> -U <user> mealtrace_restore_verify
   pg_restore -h <staging-host> -U <user> -d mealtrace_restore_verify --no-owner staging-backup.dump
   Expand-Archive -Path staging-photos-backup.zip -DestinationPath D:\restore-verify-photos -Force
   ```
4. Start a disposable Staging API instance configured with `ConnectionStrings__MealTrace` pointing to `mealtrace_restore_verify` **and** `PhotoStorage__RootPath=D:\restore-verify-photos`, then verify:
   - `SELECT count(*) FROM "__EFMigrationsHistory";` equals `31`.
   - `GET /api/reports/{R1}/csv` and `GET /api/reports/{R1}/pdf` return `200 OK` with identical `ApprovedHash = H1`.
   - `GET /api/parent/students/{studentId}/photos/{photoId}/content` returns `200 OK` with exact image bytes (`SHA-256` matches pre-backup photo) for linked `Parent PA`, `403 Forbidden` for unlinked `Parent PX`, and `GET /api/admin/photos/{photoId}/content` returns `200 OK` for `Admin A`.
   - Verify zero orphan photo metadata rows (every `ServingPhotos` row resolves to an existing file in `D:\restore-verify-photos`).
5. Drop `mealtrace_restore_verify` and remove `D:\restore-verify-photos` after capturing `w06-06-restore.log`.

### 9.3 `W06-06` Backup/Restore Checklist vs. 5-Laptop Demonstration Readiness Checklist
Keep these two checklists distinct (BM04 does **not** require performing 5 separate database restorations; only 1 independent Staging backup/restore rehearsal is required, alongside demonstration readiness across all 5 workflow owners):

**A. Independent `W06-06` Technical Evidence Checklist (1 rehearsal):**
- [ ] **31 EF Core migrations verified:** `test-postgres-migrations.ps1` parity log (`0 → 31` == `30 → 31`) + `__EFMigrationsHistory` count = `31` on Staging and restored DB.
- [ ] **Approved-report hash integrity verified:** Pre-backup and post-restore `ApprovedHash = H1` match across JSON, CSV, and PDF exports.
- [ ] **Private photo storage consistency verified:** `LocalPhotoStorage` archive restored alongside PostgreSQL; authorized private reads (`200` for linked Parent PA / Admin A; `403` for unlinked Parent PX) verified post-restore.
- [ ] **3-year benchmark & Vietnamese PDF attached:** `dataset-3y-manifest.json`, `w06-06-benchmark.json` (read-only preview vs non-contaminating create separated), and inspected `sample-vn.pdf`.

**B. Five-Laptop Demonstration Readiness & Owner Evidence Packs:**
- [ ] **All 5 workflow owners ready on the exact RC SHA:** Đạt (WF-01 / `DS-01a/b`), Hùng (WF-02 / `DS-02a/b`), Nam (WF-03 & WF-04 / `DS-03a/b`, `DS-04a/b`), Cường (WF-05 + Android device / `DS-05a/b`), Bảo (WF-06 / `DS-06a/b`).

---

## 10. Twelve Staging Demonstration Scripts (`DS-01a/b` .. `DS-06a/b`)

Every demo must run on **real Staging** deployed from the exact **RC SHA** and be recorded in `observations.json` with `kind: "demo"` and **`environment: "staging"`** (enforced by `validate.mjs:373`). **Never** substitute isolated harness observations (`W03-04` / `S2-WF03-RECOVERY`) for `DS-03a`/`DS-03b`, never label harness evidence `"staging"`, and never mark a demo `PASSED` based on only a partial subset of actions.

| Demo ID | Type | Owner | Seed | Live Staging Steps | Expected Outcome & Blocking Prerequisites | Supporting Cases |
| --- | --- | --- | --- | --- | --- | --- |
| **DS-01a** | Main | Đạt | S1 (`Child CA` unlinked) | Parent PA registers with valid OTP → signs in → submits link request for `Child CA` → Teacher TA/Admin approves → Parent PA reads `Child CA`. | Role is `Parent` only; pending state cannot read child; approved link records actor/time; `Child CA` returns `200`. | `W01-01`, `W01-02`, `W01-04` |
| **DS-01b** | Exception | Đạt | S1 | Submit wrong/expired OTP (`400`, no user); reject link with reason (Parent still denied); Teacher TA requests Class B (`403`); cancel/revoke retains history. | Zero privilege escalation via client payload; full link history preserved; cross-class blocked `403`. | `W01-01`, `W01-02`, `W01-03` |
| **DS-02a** | Main | Hùng | S3 + `S2-WF04-SETTLED` (`30` portions) | Kitchen K drafts daily menu & views week → submits → Admin A approves & publishes → inspects kcal/macros & approved age-group comparison → creates planning estimate (`100g × 30 = 3000g`) & exports CSV. | Published menu & nutrition snapshot frozen; physical source entries separate from nutrient `SourceRef`; CSV matches `3000g`. | `W02-01..05` |
| **DS-02b** | Exception | Hùng | S3 | Attempt publish on `ml` recipe missing density or legacy missing macro → `422` listing missing field; Admin rejects with reason; Kitchen creates v2 after fix → submit/approve; unknown age group shows explicit `reference_missing` (never `0`). | Published v1 unchanged by rejected revision; missing data fails closed `422`. | `W02-01`, `W02-02`, `W02-05` |
| **DS-03a** | Main | Nam | S1 + **`S2-WF03-STAGING-A`** *(future date `D_a`, `TimeProvider.System`, distinct `MealDay` IDs)* | **(1) Pre-cutoff setup (`< D_a - 1 21:00+07:00`):** Capture `ds-03a-pre-db.txt` confirming all 3 `D_a` `MealDays` start unsettled (`SettledAt IS NULL`, `0` settlements); submit Parent PA absence & Teacher TA Class A exception. **(2) Scheduled real-time cutoff window:** Keep Staging `MealSettlementWorker` running normally; observe automatic settlement of `Breakfast` after genuine `21:00 D_a - 1` and `Lunch`/`Snack` after genuine `07:00 D_a` (zero manual `/settle` clicks); capture `ds-03a-post-db.txt`. **(3) Worker restart/retry on Staging:** Requires safe authorized Staging worker-restart capability *(currently unimplemented)*. | **Expected:** Exact meal-specific cutoffs, before-cutoff decisions included, 1 initial `Version = 1` snapshot/class with actor=`system`, idempotent after restart. **Current status: `BLOCKED` / `NOT_RUN`** on existing Staging until (a) a scheduled real-time Staging window spanning `21:00 D_a - 1` & `07:00 D_a` UTC+7 and (b) safe authorized Staging worker-restart capability (or reviewer-approved Staging demo plan) are provisioned. Do **not** pass via partial actions or `W03-04` isolated harness. | `W03-01`, `W03-02` *(isolated recovery is `W03-04`, separate from Staging demo)* |
| **DS-03b** | Exception | Nam | **`S2-WF03-STAGING-B`** *(separate future date `D_b >= D_a + 2` + cancelled `D_b + 1`, distinct `MealDay` IDs, `TimeProvider.System`)* | **(1) Pre-run & immediate checks:** Capture `ds-03b-pre-db.txt` confirming fresh unsettled `D_b` `MealDays` + cancelled `D_b + 1` `Breakfast`; verify Teacher TA calling Class B (`403`) and late absence against an already-passed cutoff meal (denied/locked snapshot unchanged). **(2) Scheduled real-time delayed-recovery window (`D_b`):** `D_b` `Breakfast` may settle normally at `D_b - 1 21:00+07:00` *(never claim `Breakfast` was delayed)*. Pause **only** the authorized Staging worker before `D_b 07:00+07:00` while keeping the Staging API reachable; submit Class A → Class B transfer at actual `D_b 07:15+07:00`; resume worker after actual `D_b 07:20+07:00`; capture `ds-03b-post-db.txt` after `D_b 07:20+07:00` and again after `D_b 21:00+07:00` (cancelled `D_b + 1` cutoff). | **Expected:** Locked decisions unchanged; unauthorized Teacher `403`; delayed `D_b` `Lunch`/`Snack` settlements use historical `07:00` membership (excluding `07:15` transfer) with zero duplicates; cancelled `D_b + 1` never settles. **Current status: `BLOCKED` / `NOT_RUN`** until authorized Staging worker pause/restart (while keeping API reachable) is provisioned across a real-time `D_b` window (or reviewer signs an explicit Staging demo disposition). Do **not** invent an API, modify shared worker settings, perform an unsafe pause, or substitute `W03-04` isolated harness evidence as `environment: "staging"`. | `W03-02`, `W03-03` *(isolated recovery is `W03-04`, separate from Staging demo)* |
| **DS-04a** | Main | Nam | `S2-WF04-SETTLED` (`A=18, B=10`) | Teacher TA submits justified `+2` amendment for Class A → Admin A approves (`A-v2 = 20`) → Kitchen K views diff (`latest total = 30`) and acknowledges with new `snapshotToken` → retries ack. | `A-v1 = 18` retained; ack records actor/time/latest version; retry returns same ack ID. | `W04-01`, `W04-03`, `W04-04` |
| **DS-04b** | Exception | Nam | `S2-WF04-SETTLED` | Run 2 concurrent reviews on same source version (or reject request); Kitchen acks with stale `snapshotToken`; Admin attempts Kitchen ack (`403`). | Concurrent loser `409` / rejected count unchanged; stale ack `409`; Admin ack `403`; total never double-counted as `48`. | `W04-02`, `W04-03`, `W04-04` |
| **DS-05a** | Main | Cường | S3 + S4 | Kitchen K records Class A serving (`20 portions`, `1000g Egg` split `600g Source A + 400g Source B`); captures photo on Android in Airplane Mode → force-kill → relaunch → reconnect → syncs 1 photo; Admin A approves; Parent PA views image bytes. | Actual lineage preserved; `capturedAt` + server `receivedAt` intact; private image bytes visible only to linked Parent PA. | `W05-01`, `W05-02`, `W05-05`, `W05-06` |
| **DS-05b** | Exception | Cường | S3 + S4 | Simulate lost response & retry upload 3×; send same `clientPhotoId` with altered bytes (`409`); Parent PX & revoked parent request photo (`403`); record serving missing `400g` source. | Single object stored (`200` same ID / `409` hash mismatch); unauthorized guardian `403`; pending/rejected hidden; missing `400g` displays explicit gap. | `W05-03`, `W05-04`, `W05-06` |
| **DS-06a** | Main | Bảo | S3 + S4 | Admin A generates Class A monthly actual report (`1000 kcal`, `50 kcal/portion`), approves (`H1`), exports **both PDF & CSV**, drills down to 2 dated receipts & responsible staff; grants Inspector I Class A scope → Inspector reads (`200`) and fails admin write (`403`). | Frozen IDs/values/hash `H1`; settled vs actual separated; Inspector scoped read works with `SupplierContact` redacted. | `W06-01`, `W06-02`, `W06-04`, `W06-05` |
| **DS-06b** | Exception | Bảo | S3 + S4 | Post-approval: correct Egg nutrient `100→110 kcal/100g` → request `Recomputed` (`+100 kcal` delta on `1000g`, As-Approved `R1`/`H1` still `1000`); apply supplier-only name correction (`0` numeric delta + non-empty source diff); draft with missing `400g` source → approval blocked `422 REPORT_SOURCE_INCOMPLETE` (Policy A). | `R1` immutable; Recomputed shows exact delta & changed IDs; missing-source gap never hidden. | `W06-02`, `W06-03` |

---

## 11. Release Candidate Manifest & Git SHA Discipline

1. **Single Release SHA Rule:** Every CI artifact (`backend.trx`, `frontend-results.json`, `mobile-results.json`), staging deployment, Android APK, `observations.json`, and `runtime-defects.json` must bind to the **exact same 40-character lowercase `releaseSha`** (`git rev-parse HEAD` on `main`).
2. **Forbidden Provenance:** Never use a `pull_request` synthetic merge commit (`refs/pull/<n>/merge`) or `pull_request_target` run. `validate.mjs` fails closed in release mode (`sample: false`) unless `eventName` is lowercase `push`, `workflow_dispatch`, `release`, or `pull_request` with `checkoutSha === releaseSha` and no `pull/<n>/merge` source.
3. **Run the Validator Offline:**
   ```powershell
   $rcSha = git rev-parse HEAD
   $env:MEALTRACE_BM04_MANIFEST = "be/artifacts/rc-$($rcSha.Substring(0,8))/manifest.json"
   node be/scripts/bm04-evidence/validate.mjs --sha $rcSha --out "be/artifacts/rc-$($rcSha.Substring(0,8))/report"
   ```
   - Exit `0` = **`GO`** (all 7 gates met: `validInputs`, `allCasesExecuted`, `ci >= 24`, `overall >= 95%`, `mandatoryMainPaths = 100%`, `demos = 6 main + 6 exception`, `runtimeDefects = 0 Critical/High`).
   - Exit `1` = **`NO-GO`** (valid pack, one or more gates still open).
   - Exit `2` = **Invalid input / digest mismatch / SHA mismatch**.

---

## 12. Evidence Folder Naming, Digests & Capture Requirements

Store each RC evidence pack in a dedicated directory inside the workspace (kept out of git commits unless explicitly archived):

```text
be/artifacts/rc-<shortSha>-<YYYYMMDD>/
├── manifest.json                  # version: 1, sample: false, releaseSha: <40-hex>
├── ci/
│   ├── backend.trx                # Downloaded from GitHub Actions backend-test-results
│   ├── backend-run.json           # Provenance (job: "backend", format: "trx", artifactSha256, eventName, checkoutSha)
│   ├── frontend-results.json      # ci-results-v1 adapter JSON from Vitest
│   ├── frontend-run.json          # Provenance (job: "frontend", format: "ci-results-v1", ...)
│   ├── mobile-results.json        # ci-results-v1 adapter JSON from Flutter test
│   └── mobile-run.json            # Provenance (job: "mobile", format: "ci-results-v1", ...)
├── observations.json              # All 6 manual/device cases + all 12 staging demos
├── runtime-defects.json           # Complete disposition (complete: true, openCritical: 0, openHigh: 0)
├── manual/
│   ├── w01-05-320.png             # + 390, 768, 1440 + w01-05-notes.txt
│   ├── w02-05-handcalc.pdf        # + API JSON + school reference approval note
│   ├── w03-04-worker.log          # + w03-04-pre-db.txt + w03-04-pre-worker-enrollments.txt (Approach B) + w03-04-post-db.txt
│   └── w06-06-benchmark.json      # + dataset-3y-manifest.json + sample-vn.pdf + w06-06-restore.log
├── device/
│   ├── w05-05-device.mp4          # + w05-05-adb.log + w05-05-upload-and-replay.json + w05-05-kitchen-photo-detail.json + w05-05-admin-pending.json
│   └── w05-06-split.png           # + w05-06-gap.png + w05-06-auth-boundary.json
├── demos/
│   └── ds-01a.mp4 ... ds-06b.mp4  # Or timestamped screenshot/API packs per demo ID
└── report/                        # Output of validate.mjs (bm04.json + bm04.md)
```

### SHA-256 Digest Helper (PowerShell)
Compute lowercase SHA-256 for every referenced file before writing `manifest.json`, `*-run.json`, `observations.json`, and `runtime-defects.json`:
```powershell
Get-ChildItem be/artifacts/rc-<shortSha>-<YYYYMMDD> -Recurse -File |
  ForEach-Object {
    $h = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$h  $($_.FullName)"
  }
```
- Every file referenced in `observations.json` and `runtime-defects.json` must be a **regular, non-empty, unshared file** inside the manifest directory (no symlinks outside root, no hard links, no `..` traversal).
- Capture timestamps in **UTC+7 (`SchoolTime`)** and include the RC SHA on-screen or in HTTP headers/logs for all manual/device/demo recordings.
