# MealTrace — BM04 Acceptance Readiness & Policy Decision Records (Baseline `50de5858`)

- **Repository:** `AliceAlicek2304/MealTrace`
- **Verified Baseline:** `origin/main` @ `50de58583154721ec4b45d5b951dc31db50c2f7e` (PRs `#19`, `#20`, `#23`, `#21`, `#22` merged)
- **Formal BM04 Status:** **All 30 BM04 cases remain `NOT_RUN`** for formal Defense 1.1 / Review 3 acceptance.
- **Evidence Boundary:**
  1. **Automated engineering regression PASS** = developer/CI test execution on disposable DB (`dotnet test`, `vitest`, `flutter test`). Proves technical behavior, **not** formal BM04 acceptance.
  2. **Acceptance-ready evidence** = confirmed `mapping.json` identity + release-SHA-bound CI TRX / `ci-results-v1` + staging/device observations + SHA-256 digests verified offline by `validate.mjs`.
  3. **Formal BM04 PASS** = `validate.mjs` returns `GO` (exit `0`) on the frozen Release Candidate SHA **plus** reviewer sign-off on open policy items and BM02 design findings.

---

## 1. W02-01 & W02-04 PostgreSQL Test Gap Closure

Prior audit identified `W02-01` and `W02-04` as `BLOCKED_BY_TEST_GAP` because `validate.mjs` enforces `requiresPostgres: true` (`backing: "postgres"` backend test required before confirmation), while `mapping.json` only listed in-memory `KitchenBe1Tests` (`backing: "fake"`).

**Resolution (scoped test + mapping update only; zero production code changes):**
- Added [`be/tests/MealTrace.Api.Tests/KitchenMenuAndEstimatePostgresTests.cs`](../../be/tests/MealTrace.Api.Tests/KitchenMenuAndEstimatePostgresTests.cs) using existing safe `AuthTestFactory(postgres: true)` (isolated random schema per test, dropped on dispose) and `[PostgresFact]`:
  - **W02-01:** `MealTrace.Api.Tests.KitchenMenuAndEstimatePostgresTests.MenuLifecycleDraftSubmitRejectResubmitPublishPreservesHistoryOnPostgreSql`
    - Verifies Kitchen draft v1 → role boundary (`403` for Kitchen calling Admin review/publish) → submit → Admin reject requiring reason (`400` without reason, `200` with reason) → blocked publish of rejected v1 (`409 MENU_STATE_INVALID`) → Kitchen v2 revision (`priorVersionId` linked) → stale v1 submit conflict (`409 MENU_VERSION_CONFLICT`) → submit/approve/publish v2 with frozen nutrition snapshot → post-publish v3 draft retaining `publishedVersion == 2`, unchanged frozen nutrition, and full 3-version PostgreSQL history.
  - **W02-04:** `MealTrace.Api.Tests.KitchenMenuAndEstimatePostgresTests.IngredientEstimateUsesLatestPortionsRejectsUnpublishedAndStaleTokensAndSanitizesCsvOnPostgreSql`
    - Verifies unpublished draft menu rejection (`422 MENU_NOT_PUBLISHED`), stale token rejection (`409 STALE_SETTLEMENT`), published menu `100g × 30` latest portions (`Class A 20 + Class B 10`) = `3000g` (`isPlanningEstimate: true`, 64-char `payloadHash`), CSV export formula neutralization (`'=SUM(1+1)`, quoted `"Pork, ""lean"""`, `400 UNSUPPORTED_FORMAT` on non-CSV), and post-amendment (`20 → 25`) stale token `409`, unchanged historical estimate, and updated `3500g` estimate with fresh token.
    - **Fixture boundary note:** In this test, settlement `Version = 2` (`20 → 25`) is inserted directly into the isolated PostgreSQL schema as a deterministic fixture to exercise `IngredientEstimateService`'s stale-token conflict, historical estimate immutability, and fresh-token recalculation. The end-to-end HTTP amendment request → review → approval workflow is covered separately by WF-04 tests (`PortionAmendmentTests.ApprovalCreatesNewVersionPreservesOriginalAndKitchenReadsAppliedTotal` and `PortionAmendmentTests.ConcurrentApprovalsOfDifferentRequestsOnSameSourceHaveOneWinner`).
- Updated [`be/scripts/bm04-evidence/mapping.json`](../../be/scripts/bm04-evidence/mapping.json) to include both `backing: "postgres"` test identities alongside existing `backing: "fake"` unit leads, while keeping `mappingState: "unresolved"` pending owner (Hùng) sign-off.
- **Local Disposable PG18 Verification:** `2/2 PASSED` (`0 failed`, `0 skipped`) on ephemeral local PostgreSQL 18 (`127.0.0.1`, destroyed immediately after run).

---

## 2. Policy Gate Decision Records (W02-05 & W06-02..W06-05)

Classification legend:
- **A** — Already resolved and documented in repo/contract.
- **B** — Needs an acceptance-document correction (ledger vs actual API).
- **C** — Needs a reviewer / product-policy / school-data sign-off.
- **D** — Genuine implementation defect.

| Gate / Case | Topic | Classification | Current Implementation & Test Evidence | Decision / Action Required |
| --- | --- | --- | --- | --- |
| **W02-05** | Approved age-group nutritional reference & basis | **C** (Needs school-approved data + reviewer decision) | `NutritionReferenceEndpoints.cs` (`GET /api/kitchen/nutrition-references`, `POST /api/admin/nutrition-references`) + `KitchenBe1Tests.PublicationRecordsHowTheAgeComparisonWentWithoutInventingRanges` + `KitchenNutritionV13Tests.AgeGroupComparisonUsesRecordedRangesWithTheirSource` implement versioned, source-backed ranges and fail closed (`reference_missing` / `reference_basis_mismatch`). Monthly reports explicitly emit `UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE` (`MonthlyReportRepository.cs:200`). | **No code defect.** Obtain school-approved preschool reference table (age group, nutrient, min/max, basis, official source) from PO/school, seed in staging (never substitute synthetic test numbers), and obtain reviewer confirmation that monthly report scope remains `UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE` in v1.4. |
| **W06-02** | Missing-source approval policy | **A** (Resolved internally) + **C** (Formal reviewer sign-off) | [`docs/monthly-report-approval-contract-v1.md`](../monthly-report-approval-contract-v1.md) (approved 2026-12-04) locks **Policy A**: missing/incomplete physical source or explicit source gap blocks approval with HTTP `422 REPORT_SOURCE_INCOMPLETE`; nutrient `SourceRef` is never treated as a supplier. Enforced in `MonthlyReportRepository.cs:276-282` and verified in `ReportDraftMigratedPostgresTests.MonthlyApproval_ValidationRbacImmutableDocumentAndCorrections`. | **Keep Policy A unchanged.** Present `monthly-report-approval-contract-v1.md` and PG test evidence to reviewers at Review 3 to formally close LD-09 ("Policy A vs B"). |
| **W06-03** | `ValidAt` & historical recomputation | **A** (Resolved & locked — Option D) | Team Leader selected **Option D for v1.4** ([`docs/be3/PR19-NAM-REVIEW-RESOLUTION.md`](../be3/PR19-NAM-REVIEW-RESOLUTION.md#L184-L188)): strict day-level semantics in `SchoolTime` (UTC+7); reject mid-period recomputation when any frozen approved meal has `Date > SchoolTime.Today(ValidAt)` with HTTP `422 HISTORICAL_INPUTS_INCOMPLETE`; no intraday `ServedAt`; no Migration #32. Enforced in `MonthlyReportRepository.cs:176-178` and verified in `ReportDraftMigratedPostgresTests`. | **Locked for v1.4 — do not reopen.** Present Option D decision record at Review 3; intraday `ServedAt` remains a documented v2 enhancement. |
| **W06-04** | Unapproved-export HTTP `404` vs `409` | **B** (Acceptance-doc mismatch) + **C** (Reviewer confirmation) | Actual endpoints `GET /api/reports/{id}/csv` and `GET /api/reports/{id}/pdf` (`MonthlyReportReadEndpoints.cs:63-94`) return HTTP **`404 Not Found`** when no approved document exists (draft, rejected, or missing ID), verified in `ReportDraftMigratedPostgresTests.cs:940-948, 1072-1073`. However, P3 §5/§7 ledger (`backend-task-assignment-phase3-v1.4.md:164,271`) cited `409`. Note: `POST /api/admin/reports/{id}/inspector-scopes` returns `409 REPORT_NOT_APPROVED` (`MonthlyReportReadEndpoints.cs:109-110`). | **Do not unilaterally change code or ledger.** Recommended: reviewer confirms actual **`404 Not Found`** on frozen-artifact read/export routes (hides unapproved drafts from scoped readers) and signs off updating P3 §7 `W06-04` expectation from `409` to `404`, allowing `W06-04` mapping confirmation. |
| **W06-05** | Inspector scoped access & redaction | **A** (Resolved in architecture `LD-01`) + **C** (Formal reviewer sign-off) | Implements `LD-01` (4 standard roles; no 5th global Inspector role). `MonthlyReportReadEndpoints.cs:98-221` enforces active `InspectorGrant` (`ExpiresOn >= SchoolTime.Today`) + active non-revoked `MonthlyReportInspectorScope` covering every `ClassId` and `[PeriodStart, PeriodEnd]` of an `APPROVED` report; blocks staff roles on inspector path; strips `SupplierContact = null` (`Redact`); adds `Cache-Control: no-store, private` + `nosniff`. Verified in `ReportDraftMigratedPostgresTests.MonthlySlice3_RecomputeFrozenExportsAndInspectorScope` + `AuditTests.ExportRangeEncodingInjectionMaskingAndNestedRedaction` + `KitchenVersionAuditTests`. | **No code defect.** Present `LD-01` + PG/unit evidence for reviewer sign-off confirming scoped-grant Inspector access satisfies FR-22/M5. |

---

## 3. Reconciled 30-Case BM04 Readiness Classification

All 30 cases remain formally **`NOT_RUN`**. Technical readiness is distinguished from formal reviewer acknowledgment: `W06-03` (Option D) is locked by the Team Leader for v1.4, implemented, and tested, so it is **`READY_TO_RUN`** technically (requiring only formal reviewer acknowledgment at Review 3, not an open policy blocker). Closing `W02-01` and `W02-04` eliminates `BLOCKED_BY_TEST_GAP` (`2 → 0`):

| Readiness Category | Count | Case IDs | Notes |
| --- | ---: | --- | --- |
| **READY_TO_RUN** (CI automated; candidate tests exist & verified in source) | **21** | `W01-01`, `W01-02`, `W01-03`, `W01-04`, **`W02-01`**, `W02-02`, `W02-03`, **`W02-04`**, `W03-01`, `W03-02`, `W03-03`, `W04-01`, `W04-02`, `W04-03`, `W04-04`, `W05-01`, `W05-02`, `W05-03`, `W05-04`, `W06-01`, **`W06-03`** | `W02-01` and `W02-04` moved from `BLOCKED_BY_TEST_GAP` → `READY_TO_RUN`; `W06-03` is technically `READY_TO_RUN` under Team Leader Option D (awaiting formal reviewer acknowledgment only). `W04-01` & `W04-02` are `mappingState: "confirmed"`; remaining 19 CI cases stay `"unresolved"` pending owner confirmation (`TKT-06`) and FE/Flutter CI wiring (`TKT-05`) for `W01-01`, `W01-02`, `W01-04`, `W02-01`, `W04-03`, `W05-02`. |
| **BLOCKED_BY_TEST_GAP** | **0** | *(none)* | Previously `W02-01`, `W02-04` — closed via `KitchenMenuAndEstimatePostgresTests.cs`. |
| **BLOCKED_BY_REVIEW_OR_POLICY** | **4** | `W02-05`, `W06-02`, `W06-04`, `W06-05` | `W06-02` (Policy A) & `W06-05` (LD-01) are implemented & documented, awaiting formal reviewer sign-off; `W06-04` needs `404` vs `409` ledger sign-off; `W02-05` needs school-approved preschool reference table + reviewer sign-off. |
| **MANUAL_ONLY** (Staging / Physical Android / Isolated Harness) | **4** | `W01-05`, `W03-04`, `W05-05`, `W05-06` | `W01-05` (FE responsive 320/390/768/desktop), `W03-04` (**currently blocked by test infrastructure** until an isolated controllable-clock harness is provisioned — Staging uses `TimeProvider.System`), `W05-05` & `W05-06` (real Android device capture/kill/sync/split-source). |
| **NEEDS_TEST_DATA** (Staging 3-year benchmark & restore) | **1** | `W06-06` | Requires documented 3-year staging dataset, NFR-06 timing (`<=5s` register, `<=10s` report), Vietnamese PDF check, 12-story pack, and PostgreSQL + `LocalPhotoStorage` restore proof. |
| **Total** | **30** | `W01-01` .. `W06-06` | **All 30 formally `NOT_RUN`** until RC SHA pack passes `validate.mjs` (`GO`). |

### Evidence Validator & Mapping Audit Findings (Phase 2)
1. **All 24 CI-designated cases** now map to real, discoverable test identities in source (`be/tests`, `fe/src`, `mobile/test`), and every `requiresPostgres: true` case now has at least one `job: "backend", backing: "postgres"` test identity.
2. **Owner confirmation gate preserved:** Only `W04-01` and `W04-02` remain `mappingState: "confirmed"`. The other 22 CI cases stay `"unresolved"` until their respective owners (Đạt, Hùng, Nam, Cường, Bảo) sign off.
3. **CI coverage gaps outside backend:** `.github/workflows/backend-ci.yml` still lacks `frontend` (`vitest` → `ci-results-v1`) and `mobile` (`flutter test` → `ci-results-v1`) jobs (`TKT-05`), which blocks automated RC evidence for `W01-01`, `W01-02`, `W01-04`, `W02-01`, `W04-03`, and `W05-02`.
4. **Sub-assertion checks for owners before marking `"confirmed"`:**
   - `W01-03` (Đạt): confirm class-scoped import denial (`403`) is covered alongside roster/portions/decisions/exceptions.
   - `W03-01` (Nam): confirm unknown `mealType` → `400` assertion is mapped alongside `SchoolTimeTests`.
   - `W03-03` (Nam): confirm teacher wrong-class `403` and parent range update/cancel keeping locked snapshots are mapped alongside `Worker_SkipsCancelledMealDay`.
   - `W04-04` (Nam): confirm `A18→20, B10` latest total `30` (not history sum `48`) is mapped alongside `PostgreSqlMissingHistoricRosterMustNotInventAddedChildren`.
