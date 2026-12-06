# MealTrace — BE3 (WF-06 Monthly Reporting) Acceptance Dry-Run Report

> **Scope & Status Boundary:** This document is an **engineering acceptance dry-run** for BE3 (`WF-06 Monthly Reporting`, `W06-01`..`W06-05`) executed on a disposable local PostgreSQL 18 instance. It is **NOT** formal Review 3 / Defense 1.1 acceptance. **All 30 formal BM04 cases (`W01-01`..`W06-06`) remain `NOT_RUN`.**

---

## 1. Verified Upstream Baseline & Execution Identity

- **Repository:** `AliceAlicek2304/MealTrace`
- **Verified Upstream `origin/main` HEAD SHA:** `3fce53b6eb58d8c07b370e6ae57b3038863169c4` (`Merge pull request #27 from AliceAlicek2304/acceptance/bm04-readiness-hardening`)
- **PR #27 Ancestor Verification:** `git merge-base --is-ancestor e94f0ecf01f5f459e8c96b1fd43ef99ce28164e1 origin/main` exited `0` (confirmed ancestor).
- **Isolated Dry-Run Branch / Worktree:** `acceptance/be3-wf06-dryrun` (`D:\Capstone\MealTrace-be3-wf06-dryrun`, branched directly from `3fce53b6eb58d8c07b370e6ae57b3038863169c4`; PR #27 branch untouched).
- **Test Execution Baseline:** `3fce53b6eb58d8c07b370e6ae57b3038863169c4` + test-only updates in `ReportDraftMigratedPostgresTests` (added `MonthlyAcceptanceDryRun_ExactRecompute100To110Over1000gAndSupplierContactRedaction` with non-vacuous lineage/redaction assertions, and decoupled `InspectorGrant.ExpiresOn` from fixed historical `Day` via `SchoolTime.Today(DateTimeOffset.UtcNow)`). **Zero production code changes; `mapping.json` untouched (`mappingState` remains `"unresolved"`).**

---

## 2. Test Environment & PostgreSQL Version

| Component | Verified Value |
| --- | --- |
| **OS / Host** | Windows (local isolated worktree) |
| **.NET SDK / Tools** | `.NET 8.0.421`, `dotnet-ef 8.0.11` |
| **Node.js** | `v26.13.1` |
| **PostgreSQL Server** | **PostgreSQL `18.6`** (`C:\Program Files\PostgreSQL\18\bin`, ephemeral `initdb` cluster on `127.0.0.1:<random-port>`, `scram-sha-256`, `UTF8`, `locale=C`, destroyed immediately after run) |
| **Shared Infrastructure Touched** | **None.** Zero connections to Supabase Development, Staging, Production, or Golden DB. |
| **EF Core Migrations Applied** | **31 / 31** (`20260930031430_InitialCreate` .. `20261205152119_MonthlyReportConcurrencyAndTriggerHardening`), 0 pending. |
| **Migration Parity Rehearsal** | `be/scripts/test-postgres-migrations.ps1` **PASS** (`22 -> 31` upgrade parity vs fresh `0 -> 31` schema dump exact match; 6 legacy fixture rows preserved). |
| **BM04 Evidence Validator Tests** | `node --test be/scripts/bm04-evidence/validate.test.mjs` — **38 / 38 PASS** (`0 fail`, `0 skip`). |
| **Focused BE3 Test Run** | `dotnet test` (`Release`, `--blame-hang-timeout 3m`) — **126 / 126 PASS** (`0 failed`, `0 skipped`, `0 notExecuted`, duration `3.16 min`). |
| **TRX Artifact Location** | `C:\Users\Acer\.gemini\antigravity\brain\875af5cd-314d-4a70-92c2-16505171094f\scratch\be3-wf06-dryrun\be3-wf06-dryrun.trx` |
| **TRX SHA-256** | `d5a8a996794a289cd2b882c25cd53dd4cd9f9cdf9f2c3e72442fbc45f744d307` |

---

## 3. W06-01 .. W06-05 Results Matrix

> **Status Legend (Strict Separation):**
> - **A. Engineering Result:** Automated test execution on disposable PG 18.6 (`PASS` / `FAIL` / `SKIP` / `BLOCKED`).
> - **B. Manual / Staging Evidence:** Pending on real Staging (`DS-06a`, `DS-06b`, RC CI run, `W06-06`).
> - **C. Formal BM04 Case Status:** **`NOT_RUN`** for all cases until frozen RC SHA pack passes `validate.mjs` (`GO`) + reviewer sign-offs.

| Case ID | Mapped Test Identity (`mapping.json`) & Supporting Dry-Run Tests | Real PG? | Schema Source | Engineering Status | Formal BM04 Status | Key Verified Assertions | Uncovered Sub-Assertions / Mapping Notes | Reviewer / Policy Sign-Off Required |
| --- | --- | :---: | --- | :---: | :---: | --- | --- | --- |
| **W06-01** | **Mapped:**<br>1. `ReportDraftMigratedPostgresTests.MonthlyDraft_FrozenAggregationLifecycleAndConflicts`<br>2. `ReportDraftMigratedPostgresTests.MonthlyApproval_ValidationRbacImmutableDocumentAndCorrections`<br>**Supporting (also PASSED):**<br>- `MonthlyApproval_SerializesConcurrentServingCorrection`<br>- `Approval_RejectsServingServiceVersionCommittedAfterReportLockBeforeDayLocks`<br>- `MonthlyReviewBlockers_ConcurrentDuplicateScopeApproval_UnscopedWritesAndDraftDeleteTrigger` | Yes (PG 18.6) | 31 EF Core migrations (`public`) | **PASS** | `NOT_RUN` | Draft create/idempotency/revision/reject; 401/403 RBAC; approve freezes canonical JSON & SHA-256 `ApprovedHash`; post-approval supplier/source/nutrient corrections leave `as-approved` JSON & hash unchanged; DB trigger blocks `UPDATE MonthlyReportApprovals` & `DELETE MonthlyReports` on `APPROVED`; concurrent duplicate `ScopeHash` approval yields 1×`200` + 1×`409 SCOPE_ALREADY_APPROVED`; interleaved serving revision returns `409 STALE_INPUTS`. | None functionally. Owner (Bảo) must confirm `mappingState: "confirmed"` in `mapping.json`; live Staging `DS-06a` pending. | Owner mapping confirmation (`TKT-06`); Staging `DS-06a`. |
| **W06-02** | **Mapped:**<br>1. `ReportDraftMigratedPostgresTests.MigratedPublicPreview_AuthorizationLineageSourcesAndSnapshot`<br>2. `ReportDraftMigratedPostgresTests.MonthlyApproval_ValidationRbacImmutableDocumentAndCorrections` | Yes (PG 18.6) | 31 EF Core migrations (`public`) | **PASS** | `NOT_RUN` | Serving → dish → ingredient use → 2 dated `IngredientSourceEntryVersion` receipts (`600g` + `400g`) → 2 physical `SupplierRevision`s (`Frozen Farm`, `Other Farm`); missing source emits explicit `EXPLICIT_GAP` + `MissingQuantity`/`MissingReason`; Policy A blocks approval with `422 REPORT_SOURCE_INCOMPLETE` and creates no approved document; nutrient `SourceRef` is never treated as physical supplier. | Missing-source gap fixture in PG test uses `100 ml` (`volumeIngredient`) rather than `400g` Egg from `DS-06b` prose (identical `EXPLICIT_GAP` → `422 REPORT_SOURCE_INCOMPLETE` code path; `600g + 400g` split is verified on the `1000g` ingredient). | **Formal reviewer sign-off** locking **Policy A** (`docs/monthly-report-approval-contract-v1.md`, LD-09); owner mapping confirmation; Staging `DS-06a`/`DS-06b`. |
| **W06-03** | **Mapped:**<br>1. `ReportDraftMigratedPostgresTests.MonthlySlice3_RecomputeFrozenExportsAndInspectorScope`<br>**Supporting (also PASSED):**<br>- `MonthlyReviewBlockers_MultiDateTemporalRecompute_UtcPlus7AndExports`<br>- `HistoricalSourceRevision_ChoosesNewestKnownRevisionValidForMealDate`<br>- `MonthlyAcceptanceDryRun_ExactRecompute100To110Over1000gAndSupplierContactRedaction` *(added test-only)* | Yes (PG 18.6) | 31 EF Core migrations (`public`) | **PASS** | `NOT_RUN` | Approved R1 & CSV remain immutable; exact nutrient `100 -> 110 kcal/100g` over `1000g` produces `Approved=1000`, `Recomputed=1100`, `Delta=+100 kcal` (newly verified on PG 18.6); supplier-only correction produces `0` numeric delta + `SUPPLIER_NAME` diff with `Reason`; Option D `SchoolTime` UTC+7 (`02:00+07:00`) selects per-meal nutrient & source revisions; mid-period `ValidAt` before an approved meal date rejects with `422 HISTORICAL_INPUTS_INCOMPLETE` and creates 0 recomputation rows. | `mapping.json` for `W06-03` currently maps only `MonthlySlice3_RecomputeFrozenExportsAndInspectorScope` (which uses `12.5g` & `100->200` and does not exercise Option D `422 HISTORICAL_INPUTS_INCOMPLETE`). Recommend Bảo also add `MonthlyReviewBlockers_MultiDateTemporalRecompute_UtcPlus7AndExports` and `MonthlyAcceptanceDryRun_ExactRecompute100To110Over1000gAndSupplierContactRedaction` when confirming `mapping.json`. | **Team Leader Option D locked for v1.4** — formal reviewer acknowledgment at Review 3; owner mapping confirmation; Staging `DS-06b`. |
| **W06-04** | **Mapped:**<br>1. `ReportDraftMigratedPostgresTests.MonthlySlice3_RecomputeFrozenExportsAndInspectorScope` *(PG 18.6)*<br>2. `ReportCsvWriterTests.KeepsMaliciousSupplierNamesAndSourceReferencesInsideTheirOwnFields` *(unit/fake)*<br>**Supporting (also PASSED):**<br>- `MonthlyExport_ApprovedArtifactsAndRejectedDraftAreSeparated` *(PG 18.6)* | 1 Yes (PG 18.6), 1 No (Unit) | 31 EF Core migrations (`public`) / Pure unit | **PASS** | `NOT_RUN` | Approved CSV (`UTF-8 BOM`, `AS_APPROVED`, `ApprovedHash`, `AlgorithmVersion`, `RoundingVersion`, `kcalPer100G`, deterministic replay) & PDF (`%PDF-`, valid `PdfReader.Open`, `PageCount >= 1`) return `200 OK`; formula injection (`=SUM(1,1)` → `'=SUM(1,1)`), quotes, and newlines safely escaped; rejected/unapproved drafts return actual HTTP **`404 Not Found`** on `/api/reports/{id}/csv` and `/pdf`; stale/rejected approval preserves draft history. | **404-vs-409 mismatch remains OPEN:** actual `MonthlyReportReadEndpoints.cs:63-94` returns `404 Not Found` for unapproved/rejected exports, whereas P3 §7 ledger cited `409`. Do not alter code or ledger unilaterally. | **OPEN reviewer reconciliation (`404` vs `409`)** required before confirming `W06-04` mapping; Staging `DS-06a` PDF/CSV visual check. |
| **W06-05** | **Mapped:**<br>1. `ReportDraftMigratedPostgresTests.MonthlySlice3_RecomputeFrozenExportsAndInspectorScope` *(PG 18.6, migrated)*<br>2. `KitchenVersionAuditTests.IngredientAndRecipeAuditUsesPersistedVersionsOnPostgres` *(PG 18.6, `GenerateCreateScript()`)*<br>3. `AuditTests.ExportRangeEncodingInjectionMaskingAndNestedRedaction` *(in-memory `MemorySource`, fake)*<br>**Supporting (also PASSED):**<br>- `MonthlyInspector_GrantScopeRevocationExpiryAndWrongRole` *(PG 18.6, migrated)*<br>- `MonthlyReviewBlockers_JwtActorIdentityTwoAdmins_LocationHeadersAndInspectorScopeRules` *(PG 18.6, migrated)*<br>- `MonthlyAcceptanceDryRun_ExactRecompute100To110Over1000gAndSupplierContactRedaction` *(PG 18.6, migrated — added test-only)* | 2 Mapped Yes (PG 18.6), 1 Mapped No (Unit/Fake) | Mixed: 31 EF Core migrations (`ReportDraftMigratedPostgresTests`) + `GenerateCreateScript()` (`KitchenVersionAuditTests`) + in-memory (`AuditTests`) | **PASS** | `NOT_RUN` | `InspectorGrant` + `MonthlyReportInspectorScope` allows scoped Class A read/trace/CSV/PDF (`200`), denies unscoped Class B/other report/admin writes (`403`), rejects wrong roles (`403`), rejects scope on draft (`409 REPORT_NOT_APPROVED`) & duplicate active scope (`409 INSPECTOR_SCOPE_ALREADY_ACTIVE`), revokes (`204` → `403`), expires (`401`); `SupplierContact` redacted (`Redacted=true`, `SupplierContact=null`, secret contact absent from JSON/trace/CSV) with `Cache-Control: no-store, private` & `X-Content-Type-Options: nosniff`; audit export masks phones/secrets & escapes formulas; ingredient/recipe version audit persisted on PG. | `MonthlySlice3_RecomputeFrozenExportsAndInspectorScope` alone does not assert `SupplierContact` redaction or `no-store`/`nosniff` headers — those are now explicitly verified in `MonthlyAcceptanceDryRun_ExactRecompute100To110Over1000gAndSupplierContactRedaction` and `MonthlyReviewBlockers_JwtActorIdentityTwoAdmins_LocationHeadersAndInspectorScopeRules`. Recommend Bảo include them when confirming `W06-05` in `mapping.json`. Note also `KitchenVersionAuditTests` uses `AuthTestFactory(postgres: true)` (`GenerateCreateScript()`), not EF migrations. | **Formal reviewer sign-off** confirming `LD-01` scoped-grant Inspector model satisfies FR-22/M5; owner mapping confirmation; Staging `DS-06a`. |

---

## 4. Evidence Separation Summary (A vs. B vs. C)

### A. Engineering Tests Passed (Completed in this Dry-Run)
- **Focused BE3 / WF-06 Suite (disposable PG 18.6 + unit):** `126 / 126 PASSED`, `0 failed`, `0 skipped` (`be3-wf06-dryrun.trx`, SHA-256 `d5a8a996794a289cd2b882c25cd53dd4cd9f9cdf9f2c3e72442fbc45f744d307`), including:
  - `16/16` PostgreSQL tests (real PG 18.6, 31 EF Core migrations) plus `1/1` non-PostgreSQL configuration test (`PrivateHostConfigurationIsPreparedBeforeStartupAndFailsClosed`) in `ReportDraftMigratedPostgresTests`.
  - `KitchenVersionAuditTests` (`2 / 2`, PG 18.6 + SQLite).
  - `ReportCsvWriterTests`, `AuditTests`, `MonthlyReportReviewBlockersTests`, `MonthlyReportDiscoveryTests`, `ReportDraftEndpointTests`, `ActualUseNutritionCalculatorTests`, `CloudDNutritionFixtureTests`.
- **PostgreSQL 18.6 Migration Parity (`test-postgres-migrations.ps1`):** `PASS` (`22 -> 31` vs `0 -> 31` identical schema dump; 6 legacy fixture rows preserved; 0 pending model changes).
- **BM04 Evidence Validator (`validate.test.mjs`):** `38 / 38 PASSED`.

### B. Manual / Staging Evidence Pending
- Live Staging `DS-06a` (Main) and `DS-06b` (Exception) execution & recordings on the frozen RC SHA (`environment: "staging"`).
- RC SHA GitHub Actions CI run (`push`/`release` event, never `pull_request` merge commit) producing `backend.trx`, `frontend-results.json`, and `mobile-results.json`.
- `W06-06` 3-year benchmark, Vietnamese PDF visual/pagination inspection, and consistent PostgreSQL + `LocalPhotoStorage` backup/restore rehearsal.

### C. Formal BM04 Case Status
- **`W06-01`, `W06-02`, `W06-03`, `W06-04`, `W06-05`, `W06-06` (and all other 24 BM04 cases): `NOT_RUN`.**
- None of the engineering passes above are converted into formal BM04 `PASSED` outcomes.

---

## 5. Functional Gaps & Legitimate Policy / Reviewer Blockers

### Functional / Code Defects Found
- **None (0 production defects discovered).** All WF-06 lifecycle, lineage, Policy A completeness, Option D temporal recomputation, frozen CSV/PDF export, inspector scope/expiry/revocation, `SupplierContact` redaction, security headers, concurrency, and DB immutability trigger assertions passed on real PostgreSQL 18.6.
- **Test Coverage Gaps Closed (Test-Only):** Added `ReportDraftMigratedPostgresTests.MonthlyAcceptanceDryRun_ExactRecompute100To110Over1000gAndSupplierContactRedaction` to explicitly verify on migrated PG 18.6: (1) exact `100 -> 110 kcal/100g` over `1000g` = `+100 kcal` delta (`W06-03`), and (2) non-null `SupplierRevision.Contact` redaction (`SupplierContact == null`, secret absent from JSON/trace/CSV) plus `Cache-Control: no-store` / `X-Content-Type-Options: nosniff` on inspector endpoints (`W06-05`).

### Open Policy / Reviewer Blockers (Legitimate — Not Code Bugs)
1. **`W06-04` (`404` vs `409` Reconciliation — Classification B + C, OPEN):** `MonthlyReportReadEndpoints.cs:63-94` returns `404 Not Found` when exporting an unapproved/rejected report, while P3 §7 ledger cited `409`. Reviewer sign-off is required to confirm `404` and update the ledger before confirming `W06-04` mapping.
2. **`W06-02` (Policy A — Classification A + C):** Implemented and documented in `docs/monthly-report-approval-contract-v1.md` (`422 REPORT_SOURCE_INCOMPLETE`); requires formal Review 3 sign-off to close LD-09.
3. **`W06-05` (`LD-01` Scoped-Grant Inspector — Classification A + C):** Implemented without a 5th global staff role; requires formal Review 3 sign-off confirming FR-22/M5 compliance.
4. **`W06-03` (Option D Day-Level `ValidAt` — Classification A):** Locked by Team Leader for v1.4 (`docs/be3/PR19-NAM-REVIEW-RESOLUTION.md:184-188`); requires formal Review 3 acknowledgment (intraday `ServedAt` deferred to v2).
5. **Owner Mapping Confirmation (`mappingState: "unresolved"`):** `W06-01`..`W06-05` remain `"unresolved"` in `be/scripts/bm04-evidence/mapping.json` pending owner (Bảo) review and confirmation (and optional inclusion of the additional PG tests noted in §3).

---

## 6. `W06-06` Prerequisites (Before Executing `W06-06`)

Per `docs/acceptance/REVIEW3-ACCEPTANCE-RUNBOOK.md` §9, `W06-06` remains `NEEDS_TEST_DATA` / `NOT_RUN` until all four prerequisites are satisfied on an isolated staging/benchmark PostgreSQL 18 database:

1. **Documented 3-Year Synthetic Dataset (`dataset-3y-manifest.json`):** 3 academic years (`2024-2025`, `2025-2026`, `2026-2027`) with recorded `COUNT(*)` per table, hardware specs, PostgreSQL version, concurrency level, and clean baseline dump (`perf-3y-baseline.dump`). Never substitute the 20-child demo seed.
2. **NFR-06 5s / 10s Benchmark Protocol (`w06-06-benchmark.json`):**
   - Class register read (`GET /api/classes/{classId}/students`) `<= 5.0 s`.
   - Monthly report read-only preview (`POST /api/report-drafts/preview`) `<= 10.0 s`.
   - Monthly report draft create (`POST /api/admin/reports/drafts`, `201 Created` only, unique `clientRequestId` per request, non-contaminating via baseline restore or disjoint scopes) `<= 10.0 s`.
   - Reviewer confirmation of proposed `30 requests` + `p95` / `max` statistic (zero silent retries or dropped `4xx`/`5xx`).
3. **Vietnamese PDF Visual & Pagination Check (`sample-vn.pdf`):** Visually inspect every page of an exported approved/recomputed Vietnamese PDF for diacritics (no tofu/boxes), clean table pagination, `ApprovedHash`, `AlgorithmVersion`, `RoundingVersion`, lineage receipts, and `RECOMPUTED` comparison table.
4. **Consistent Backup & Restore Rehearsal (`w06-06-restore.log`):** Quiesce writes, capture `pg_dump -Fc` **and** `PhotoStorage:RootPath` (`LocalPhotoStorage`) archive together, restore into isolated `mealtrace_restore_verify` + temp photo root, and verify 31 migrations, identical `ApprovedHash` across JSON/CSV/PDF, zero orphan photo rows, and authorized (`200`) vs unauthorized (`403`) private photo byte reads.

---

## 7. BE3 Engineering Verdict

- **BE3 (WF-06) Engineering Dry-Run Verdict (`W06-01`..`W06-05`):** **ENGINEERING GO**
  - All 126 focused BE3/WF-06 tests (including `16/16` PostgreSQL tests plus `1/1` non-PostgreSQL configuration test in `ReportDraftMigratedPostgresTests`, and `1/1` PostgreSQL 18.6 audit integration test) passed with `0` failures and `0` skips.
  - PostgreSQL 18.6 migration parity (`22 -> 31` vs `0 -> 31`) and BM04 validator tests (`38/38`) passed cleanly.
  - Zero production defects were found; the two test-coverage nuances (`+100 kcal` exact fixture math and `SupplierContact` redaction) are now covered on migrated PG 18.6.
- **Formal BM04 Review 3 Acceptance Verdict:** **NOT READY / `NOT_RUN`** (blocked by open reviewer/policy sign-offs, owner `mappingState` confirmation, Staging `DS-06a/b` execution, and `W06-06` 3-year benchmark/restore).

---

## 8. Exact Next Actions Required Before Formal 30-Case BM04 Execution

1. **Reviewer Sign-Off Meeting (Policy & Ledger):**
   - Reconcile `W06-04` unapproved export `404` (actual API) vs `409` (P3 §7 ledger).
   - Formally sign off `W06-02` Policy A, `W06-05` `LD-01` scoped-grant Inspector, and acknowledge `W06-03` Option D (plus `W02-05` school-approved nutrition reference table).
2. **Owner Confirmation of `mapping.json` (`TKT-06`):**
   - Bảo reviews and confirms `W06-01`..`W06-05` (`mappingState: "confirmed"`), optionally adding `MonthlyReviewBlockers_MultiDateTemporalRecompute_UtcPlus7AndExports`, `MonthlyReviewBlockers_JwtActorIdentityTwoAdmins_LocationHeadersAndInspectorScopeRules`, and `MonthlyAcceptanceDryRun_ExactRecompute100To110Over1000gAndSupplierContactRedaction` under `W06-03` / `W06-05`.
   - Đạt, Hùng, Nam, Cường confirm their remaining CI cases.
3. **CI Wiring (`TKT-05`):** Add `frontend` (`vitest` → `ci-results-v1`) and `mobile` (`flutter test` → `ci-results-v1`) jobs to CI so all 24 CI cases produce RC-SHA-bound artifacts.
4. **Freeze RC SHA & Execute 4 Waves (`REVIEW3-ACCEPTANCE-RUNBOOK.md` §4):**
   - Wave 1: Automated CI (`backend.trx`, `frontend-results.json`, `mobile-results.json`) on exact RC SHA (`push`/`release`).
   - Wave 2: Staging manual checks (`W01-05`, `W02-05`), isolated controllable-clock harness (`W03-04`), and 12 live Staging demos (`DS-01a/b`..`DS-06a/b`).
   - Wave 3: Physical Android device tests (`W05-05`, `W05-06`).
   - Wave 4: `W06-06` 3-year benchmark, Vietnamese PDF visual check, consistent DB + `LocalPhotoStorage` backup/restore rehearsal, and offline `validate.mjs` returning exit `0` (`GO`).
