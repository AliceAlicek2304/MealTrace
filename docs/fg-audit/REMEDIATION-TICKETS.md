# Actionable Remediation Tickets (PR #19 `51212c4` Follow-Up — Stop Before Risky DB/Policy Edits)

Per Task 8, risky database immutability, concurrent source correction, migration/FK changes, and signed-policy items are documented as actionable tickets below rather than altered without team/reviewer sign-off.

## TKT-01 · Duplicate Report Scope & Recompute/Approve Retry Idempotency (`F-C1`, `F-H3`)
- **Severity:** Critical
- **Evidence:** `MonthlyReport.ClientRequestId` is nullable (`be/src/MealTrace.Domain/Entities/MonthlyReport.cs:6`), `MonthlyReports.ScopeHash` has no unique index (`MonthlyReportConfiguration.cs:13`), and `MonthlyReportRecomputeRequest` / `MonthlyReportApproveRequest` (`MonthlyReportContracts.cs:11-13`) have no `ClientRequestId` / request-key idempotency. `MonthlyReportDraftEvents` only logs `REJECTED`.
- **Minimal remediation:** Add additive uniqueness constraint for active `ScopeHash` (or explicit policy if multiple drafts for same scope are prohibited), add scoped `ClientRequestId` + `RequestHash` on `MonthlyReportRecomputations` (and command receipt or `EventId` FK) so lost-response retries return the existing artifact instead of duplicating rows.
- **Required focused test:** PG test executing two `POST /recomputations` with identical `ClientRequestId` -> single row, identical `ArtifactId`; same key + different payload -> `409`; two `POST /drafts` with `ClientRequestId = null` and identical scope -> deterministic single active draft or `409`.

## TKT-02 · Database Immutability Triggers & Composite Cross-Report FKs (`F-C2`)
- **Severity:** Critical
- **Evidence:** `20261204054238_MonthlyReportApproval.cs:74-94` and `20261204122942_MonthlyReportRecomputedInspectorScope.cs:109-118` add `BEFORE UPDATE OR DELETE` triggers to `MonthlyReportApprovals`, `MonthlyReportRecomputations`, and `MonthlyReports (OLD."State" = 'APPROVED')`, **but**:
  1. `MonthlyReportDraftVersions` and `MonthlyReportDraftEvents` have **no DB `BEFORE UPDATE OR DELETE` trigger** (EF `PrepareEnrollments` only).
  2. `mealtrace_approved_report_immutable` runs `BEFORE UPDATE OR DELETE` and executes `RETURN NEW;` when `State = 'DRAFT'` — in PostgreSQL `BEFORE DELETE`, `NEW` is `NULL`, silently turning a `DELETE` into 0 rows instead of failing, and `UPDATE` in `DRAFT` can mutate immutable `ScopeJson`/`ScopeHash`/`CreatedAt`.
  3. `MonthlyReportApprovals` uses separate single-column FKs (`MonthlyReportId`, `DraftVersionId`) instead of composite FK `(MonthlyReportId, DraftVersionId)` -> `MonthlyReportDraftVersions(MonthlyReportId, Id)` (`MonthlyReportConfiguration.cs:27-30`).
  4. `MonthlyReportInspectorScopes.UserId -> InspectorGrants.UserId` uses `DeleteBehavior.Cascade` (`MonthlyReportConfiguration.cs:99`).
- **Minimal remediation:** In additive migration `#31+`, add `BEFORE UPDATE OR DELETE` triggers on `MonthlyReportDraftVersions` and `MonthlyReportDraftEvents`, split/fix `mealtrace_approved_report_immutable` so `DELETE` raises `23514` and `DRAFT` `UPDATE` freezes `ScopeJson`/`ScopeHash`/`CreatedAt`/`CreatedByUserId`/`ClientRequestId`, add composite unique `(MonthlyReportId, Id)` + FK on `MonthlyReportApprovals`, and switch `MonthlyReportInspectorScopes` to `Restrict`.
- **Required focused test:** Direct SQL (`ExecuteSqlInterpolatedAsync`) `UPDATE`/`DELETE` against `MonthlyReportDraftVersions`, `MonthlyReportDraftEvents`, and `MonthlyReports` throws `PostgresException` `23514`; cross-report `DraftVersionId` insert fails FK constraint.

## TKT-03 · Replace 12-Table `LOCK TABLE IN SHARE MODE` & Add Safe `40001`/`40P01` Retry (`F-C3`)
- **Severity:** Critical / High
- **Evidence:** `MonthlyReportRepository.cs:118-122` (`RecomputeAsync`) and `189-193` (`ApproveAsync`) issue `LOCK TABLE "Classes", "MealDays", "PortionSettlements", "Servings", "ServingVersions", "ServedDishes", "IngredientUses", "SourceAllocations", "IngredientVersions", "IngredientSourceEntries", "IngredientSourceEntryVersions", "SupplierRevisions" IN SHARE MODE`.
- **Minimal remediation:** Replace 12-table `LOCK TABLE` with `IsolationLevel.Serializable` + `FOR UPDATE` on `MonthlyReports` + explicit `NOT EXISTS (newer successor)` check on pinned version IDs; add a bounded retry helper (opening a new `DbContext`/transaction scope on `40001`/`40P01` rather than reusing aborted transaction `25P02`) while keeping `ReportDraftEndpoints.IsTransientConcurrencyConflict` (walks full inner-exception chain for `40001`/`40P01` -> `409`, verified in `ReportDraftEndpointTests` on `codex/fg-revision-pr19`).
- **Required focused test:** Concurrent PG barrier test where `ServingVersion` correction commits in parallel with `ApproveAsync` without blocking unrelated classes/days, verifying strict serializability (`200` with old graph before correction OR `409 STALE_INPUTS` after correction) and measuring latency against NFR-06 (`<=10s`).

## TKT-04 · Historical `DeleteBehavior.Cascade` Paths & Approval Relational Retention (`F-H1`, `F-H4`)
- **Severity:** High
- **Evidence:** `MealTraceDbContextModelSnapshot.cs` retains `DeleteBehavior.Cascade` on `RecipeIngredient -> IngredientVersion/RecipeVersion`, `RecipeVersion -> Recipe`, `IngredientVersion -> Ingredient`, `ReportSnapshot -> MealDay/PortionSettlement`, `SettlementAcknowledgement -> MealDay`, `SettlementStudent -> PortionSettlement`, `PortionSettlement -> MealDay`, `MenuDish -> RecipeVersion`, and `MonthlyReportInspectorScope -> InspectorGrant`. Approved reports store JSON `text` without relational `ON DELETE RESTRICT` rows to referenced `ServingVersion`/`SourceEntryVersion`/`SupplierRevision`/`PortionSettlement`/`IngredientVersion`.
- **Minimal remediation:** Coordinate BE1/BE2/BE3 additive migration switching historical parent-child FKs to `Restrict` and (if required by DBA retention policy) adding a slim `MonthlyReportPinnedRefs` (`VersionId`, `TargetKind`, `TargetId`) table or delete triggers protecting referenced operational entities.
- **Required focused test:** Attempting SQL `DELETE` on a `Recipe`, `MealDay`, `IngredientVersion`, `ServingVersion`, or `InspectorGrant` referenced by an approved report fails FK/trigger check.

## TKT-05 · Wire FE (`npm test`/`build`), Flutter (`flutter test`/`analyze`), and RC Manifest Validation in CI (`G-C1`, `R4`)
- **Severity:** High
- **Evidence:** `.github/workflows/backend-ci.yml` runs backend/PG18 + BM04 TRX/validator checks (with `codex/fg-revision-pr19` edits), **but** has no `fe` job (`vitest run` + `tsc && vite build`) and no `mobile` job (`flutter analyze` + `flutter test`) emitting `ci-results-v1` artifacts.
- **Minimal remediation:** Add `frontend` and `mobile` jobs to `.github/workflows/backend-ci.yml` generating `ci-results-v1` JSON + provenance digests bound to `github.sha` (never PR merge commit).

## TKT-06 · Confirm 22 Unresolved BM04 Mappings, Integrate `137d4bd`, Load Preschool Reference Data, Sign BM04 §6–§8 (`G-C2`, `G-H3`, `R5`)
- **Severity:** High / Decision
- **Evidence:** `be/scripts/bm04-evidence/mapping.json` has 22/24 CI cases `"unresolved"` (all 30 BM04 cases `NOT_RUN`), with `W02-01`/`W02-04` marked `backing: "fake"` (non-qualifying PG leads) and `W06-04` actual API `404` (`MonthlyReportReadEndpoints.cs:67,81`) vs P3 §7 ledger `409`; `MonthlyReportRepository.cs:153` hardcodes `"UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE"`; local branch `137d4bd` (2 additional BM04 PG tests) is not in `51212c4`; BM04 DOCX §6/§7 vs §8 discrepancy needs formal reviewer signature.
- **Minimal remediation:** Merge/verify `137d4bd`, obtain owner sign-off to move `mapping.json` cases from `unresolved` to `confirmed`, seed school-approved `NutrientReferenceRanges` + monthly age-group scope contract, and run `validate.mjs` on final RC pack (`exit 0`).
