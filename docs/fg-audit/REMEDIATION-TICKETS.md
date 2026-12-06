# Actionable Remediation Tickets (Post-PR #19 `fda2187` Follow-Up — Stop Before Risky DB/Policy Edits)

Per Task 8, remaining database immutability, migration/FK, idempotency, and signed-policy items are documented as actionable tickets below rather than altered without team/reviewer sign-off. Items already resolved in merged PR #19 (`fda2187`, 31 EF Core migrations) are recorded in the resolved baseline section at the bottom for audit traceability.

## TKT-01 · Duplicate Active Drafts & Recompute/Approve Retry Idempotency (`F-C1`, `F-H3`)
- **Severity:** Critical
- **Status (post-PR #19 `fda2187`):** **Partially resolved.** Double-approval of two drafts with the same `ScopeHash` is now blocked at the database layer by Migration #31 (`IX_MonthlyReports_ScopeHash_Approved`: unique partial index `ON "MonthlyReports"("ScopeHash") WHERE "State" = 'APPROVED'`, mapped to `409 SCOPE_ALREADY_APPROVED` in `ReportDraftEndpoints.cs`).
- **Remaining evidence:** `MonthlyReport.ClientRequestId` is nullable (`be/src/MealTrace.Domain/Entities/MonthlyReport.cs:6`), active `DRAFT` rows have no unique partial `ScopeHash` index (so two concurrent `POST /drafts` with `ClientRequestId = null` can still create duplicate active drafts), and `MonthlyReportRecomputeRequest` / `MonthlyReportApproveRequest` (`MonthlyReportContracts.cs`) have no `ClientRequestId` + `RequestHash` idempotency key. `MonthlyReportDraftEvents` only logs `REJECTED`.
- **Minimal remediation:** Add explicit policy/unique partial index for active `DRAFT` `ScopeHash` if duplicate active drafts are prohibited, and add scoped `ClientRequestId` + `RequestHash` on `MonthlyReportRecomputations` (and command receipt or `EventId` FK) so lost-response retries return the existing artifact instead of duplicating rows.
- **Required focused test:** PG test executing two `POST /recomputations` with identical `ClientRequestId` -> single row, identical `ArtifactId`; same key + different payload -> `409`; two `POST /drafts` with `ClientRequestId = null` and identical scope -> deterministic single active draft or `409`.

## TKT-02 · Remaining Database Immutability Guards & Composite Cross-Report FKs (`F-C2`)
- **Severity:** Critical
- **Status (post-PR #19 `fda2187`):** **Partially resolved.** Migration #31 (`20261205152119_MonthlyReportConcurrencyAndTriggerHardening.cs`) added `BEFORE UPDATE OR DELETE` immutability triggers on `MonthlyReportDraftVersions` and `MonthlyReportDraftEvents`, and fixed `mealtrace_approved_report_immutable` `TG_OP = 'DELETE'` to `RETURN OLD` for `DRAFT` while raising `23514` on `APPROVED`.
- **Remaining evidence:**
  1. `mealtrace_approved_report_immutable` allows `UPDATE` in `DRAFT` to mutate immutable `ScopeJson`/`ScopeHash`/`CreatedAt`/`CreatedByUserId`/`ClientRequestId`, and `MealTraceDbContext.PrepareEnrollments()` does not guard `Delete` or immutable-field mutations on the `MonthlyReport` root entity.
  2. `MonthlyReportApprovals` uses separate single-column FKs (`MonthlyReportId`, `DraftVersionId`) instead of composite FK `(MonthlyReportId, DraftVersionId)` -> `MonthlyReportDraftVersions(MonthlyReportId, Id)` (`MonthlyReportConfiguration.cs`).
  3. `MonthlyReportRecomputations` uses separate single-column FKs (`MonthlyReportId`, `ApprovalId`) instead of composite FK `(MonthlyReportId, ApprovalId)` -> `MonthlyReportApprovals(MonthlyReportId, Id)` (does not prevent referencing an `ApprovalId` from a different report).
  4. `MonthlyReportDraftEvents` lacks composite FK `(MonthlyReportId, Version)` -> `MonthlyReportDraftVersions(MonthlyReportId, Version)` and check constraints (`Version >= 1`, `Kind IN ('REJECTED')`).
  5. `MonthlyReportInspectorScopes.UserId -> InspectorGrants.UserId` uses `DeleteBehavior.Cascade` (`MonthlyReportConfiguration.cs`).
- **Minimal remediation:** In a future team-approved additive migration, freeze immutable root columns on `MonthlyReport` `DRAFT` `UPDATE` (and guard root mutations/deletes in `PrepareEnrollments()`), add composite unique/FK constraints on `MonthlyReportApprovals`, `MonthlyReportRecomputations`, and `MonthlyReportDraftEvents` (with `Version >= 1` and `Kind` check), and switch `MonthlyReportInspectorScopes` to `Restrict`.
- **Required focused test:** Direct SQL (`ExecuteSqlInterpolatedAsync`) `UPDATE` of `ScopeHash` on `MonthlyReports` fails `23514`; cross-report `DraftVersionId` / `ApprovalId` / `Version` inserts fail composite FK constraints.

## TKT-03 · Bounded `40001`/`40P01` Retry & NFR-06 Concurrency Benchmark (`F-C3`)
- **Severity:** High
- **Status (post-PR #19 `fda2187`):** **Partially resolved.** PR #19 (`d0fe514`, `4077533`) replaced the 12-table `LOCK TABLE ... IN SHARE MODE` with targeted row locks (`FOR UPDATE` on `MonthlyReports`, `FOR SHARE` on in-scope operational rows) and single-transaction `RepeatableRead` MVCC reads in `ReadTemporalAsync`. `ReportDraftEndpoints.IsTransientConcurrencyConflict` walks the full inner-exception chain for `40001`/`40P01` -> `409` (verified in `ReportDraftEndpointTests`).
- **Remaining remediation:** Add an optional bounded server-side retry helper (opening a fresh `DbContext`/transaction scope on `40001`/`40P01` rather than reusing aborted transaction `25P02`) if retry-on-conflict is desired over fail-closed `409`, and measure concurrent approval/recompute latency against NFR-06 (`<=10s`) on the 3-year staging dataset.
- **Required focused test:** Concurrent PG barrier test verifying unrelated classes/days are not blocked during `ApproveAsync` and latency remains within NFR-06 (`<=10s`).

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
- **Evidence:** `be/scripts/bm04-evidence/mapping.json` has 22/24 CI cases `"unresolved"` (all 30 BM04 cases `NOT_RUN`), with `W02-01`/`W02-04` marked `backing: "fake"` (non-qualifying PG leads) and `W06-04` actual API `404` (`MonthlyReportReadEndpoints.cs:67,81`) vs P3 §7 ledger `409`; `MonthlyReportRepository.cs` hardcodes `"UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE"`; local branch `137d4bd` (2 additional BM04 PG tests) is not yet merged into `main`; BM04 DOCX §6/§7 vs §8 discrepancy needs formal reviewer signature.
- **Minimal remediation:** Merge/verify `137d4bd`, obtain owner sign-off to move `mapping.json` cases from `unresolved` to `confirmed`, seed school-approved `NutrientReferenceRanges` + monthly age-group scope contract, and run `validate.mjs` on final RC pack (`exit 0`).

## Resolved in Merged PR #19 (`fda2187`) — Closed Prior Review Blockers
The following 6 PR #19 review blockers raised against `51212c4` were resolved before PR #19 merged into `main` (`fda2187`) and verified by PostgreSQL/unit regression suites:
1. **`STALE_PINNED_SETTLEMENT` deadlock (`6ab9f2a`):** Serving V2 now supports explicit acknowledged settlement re-pinning and distinguishes stale settlement errors.
2. **Temporal `SchoolTime` UTC+7 & per-meal-date effective nutrients (`5743d48`, `32ad43a`):** `ReadTemporalAsync` uses day-level `SchoolTime` (UTC+7) semantics, per-meal-date effective nutrients, and Option D fail-closed `422 HISTORICAL_INPUTS_INCOMPLETE` for mid-month `ValidAt` with later approved meal dates (intraday `ServedAt` precision deferred to v2; no Migration #32).
3. **`MonthlyReportComparer` V1->V2 stability (`6113e11`):** Stabilized V1->V2 comparison across disjoint serving GUIDs and added `Quantity`/`Unit`/`ServedPortions`/`PinnedSettlement` diff coverage.
4. **PDF font resolver race & text wrapping (`6113e11`):** Synchronized `GlobalFontSettings.FontResolver` initialization and hardened `\n`/long-token wrapping in `MonthlyReportPdfExport`.
5. **Sensitive report headers & actor fail-closed (`ad7dee7`, `4077533`):** Added `Cache-Control: no-store, private`, `Pragma: no-cache`, and `X-Content-Type-Options: nosniff` on `/api/reports/*` and `/api/admin/reports/*`; aligned `POST /inspector-scopes` to return `401` on missing `"sub"`; filtered `/approve` `23505` catches by explicit `ConstraintName`; fixed `/recomputations` `Location` header.
6. **CSV/PDF provenance & `SettledPortions` accuracy (`6113e11`, `4077533`):** Added traceability fields (`BR-061`), `Comparison` output for `RECOMPUTED` exports (`BR-064`), and fixed school-wide `SettledPortions` double-counting when `ClassId == null`.
