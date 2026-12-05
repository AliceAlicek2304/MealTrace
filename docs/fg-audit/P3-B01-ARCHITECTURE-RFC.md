# P3-B01 Architecture and Integrity RFC (PR #19 Revision)

**Status:** IMPLEMENTED IN PR #19 (`51212c4d82f4950dce223f4de7408d85a6b2397d`) for Monthly Slices 1–3, with low-risk endpoint hardening applied on `codex/fg-revision-pr19` and open DB/concurrency/policy follow-ups tracked in [Remediation tickets](REMEDIATION-TICKETS.md). **Supersedes** the `e1a01e6` audit snapshot.

## Evidence boundary

- **VERIFIED SOURCE (`51212c4` + `codex/fg-revision-pr19`):** Monthly report entities, EF configurations, migrations 28–30, repository, calculator, endpoints, CSV/PDF exporters, Inspector scopes, and `ReportDraftMigratedPostgresTests.cs` / `ReportDraftEndpointTests.cs`. Local isolated PostgreSQL 18.6 verification on `codex/fg-revision-pr19`: 30/30 migrations applied cleanly; 17/17 targeted tests PASS (`8/8` `ReportDraftMigratedPostgresTests`, `3/3` `ReportDraftEndpointTests`, `6/6` `ApiContractTests`, 0 failed, 0 skipped).
- **APPROVED BUSINESS POLICY (implemented in code & [Monthly report approval contract v1](../monthly-report-approval-contract-v1.md)):**
  - Drafts (`DRAFT`) compute unrounded per-use contributions and expose explicit source/nutrition gaps without blocking creation.
  - Approval blocks missing/incomplete physical source (`422 REPORT_SOURCE_INCOMPLETE`) and incomplete mandatory nutrition (`422 REPORT_NUTRITION_INCOMPLETE`). `IngredientVersion.SourceRef` is never treated as physical supplier provenance.
  - As-Approved (`MonthlyReportApprovals`) freezes canonical JSON and `ApprovedHash` (SHA-256); reads never re-run live queries.
  - Recomputed (`MonthlyReportRecomputations`) persists a separate immutable artifact and `MonthlyReportComparison` (`NutrientDeltas` + `InputDifferences`).
  - Inspector grant-scoped read/trace/CSV/PDF (`GET /api/reports/{id}*`) is separated from Admin workflow writes (`POST /api/admin/reports/*`).
- **UNVERIFIED / EXTERNAL TO THIS BRANCH:** Local branch `137d4bd` (two additional BM04 PG tests), school-approved preschool `NutrientReferenceRange` dataset (`UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE`).

## Implemented architecture (`51212c4`)

| Concept | Actual implementation in PR #19 | Status vs RFC v1 |
| --- | --- | --- |
| Identity & scope | `MonthlyReport` (`ScopeJson`, `ScopeHash`, `ClientRequestId`, `CurrentVersion`, `State`). Single-school-per-DB: no `SchoolId` column (`F-H2 FIXED`). `ReportDraftService.NormalizeScope` sorts `ClassIds` and `MealTypes` (max 31 days, 50 classes, 10 meal types). | `F-H2` fixed; missing `UNIQUE (ScopeHash)` when `ClientRequestId` is null/distinct (`TKT-01`). |
| Lifecycle states | `State IN ('DRAFT','APPROVED')` checked by DB constraint `CK_MonthlyReports_State`; rejection recorded as `MonthlyReportDraftEvent(Kind='REJECTED')`; revisions append `MonthlyReportDraftVersion` (`F-H5 FIXED`). No `SUBMITTED` state. | `F-H5` fixed; `MonthlyReportDraftEvents` only logs `REJECTED` (`TKT-01`). |
| Draft & approval gates | `MonthlyReportRepository.CreateAsync`, `ReviseAsync`, `RejectAsync`, `ApproveAsync` in `be/src/MealTrace.Infrastructure/Persistence/Repositories/MonthlyReportRepository.cs`. `ApproveAsync` re-reads live graph, verifies `ExpectedVersion` + `InputsHash`, checks serving/settlement/allocations/nutrients, writes `MonthlyReportApproval`, flips `State='APPROVED'`. | `TryActor(HttpContext, out string actor)` hardened on `codex/fg-revision-pr19` to read JWT `"sub"` (`JwtRegisteredClaimNames.Sub`) / `NameIdentifier` and fail closed with `401` (unsafe `"admin"` fallback removed); full inner-exception chain `40001`/`40P01` (`PostgresException` or wrapped `DbUpdateException`) mapped to `409`. |
| Canonicalization & hash | `MonthlyReportCalculator.CanonicalJson` (`System.Text.Json`) stored as PostgreSQL `text` (no `jsonb` reformatting, no `pgcrypto`, no `tzdbVersion` in hash -> `F-H5 FIXED`). SHA-256 lower-hex stored in `InputsHash`, `PayloadHash`, `ApprovedHash`. | Verify `decimal` trailing-zero scale consistency if inputs ever originate outside Npgsql `numeric` reads. |
| Recompute & comparison | `RecomputeAsync` reads temporal graph via `ReportDraftReadRepository.ReadTemporalAsync(scope, validAt, knownAt)`, verifies meal scope parity and completeness, computes `MonthlyReportComparer.Compare`, appends `MonthlyReportRecomputation`. Supplier-name-only correction produces 0 nutrient deltas + `SUPPLIER_NAME` / `SUPPLIER_REVISION` differences. | Age-group reference comparison emits `UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE` (`TKT-06`); `RecomputeAsync` lacks `ClientRequestId` idempotency (`TKT-01`). |
| Exports & Inspector scope | `MonthlyReportReadEndpoints.cs` (`GET /api/reports/{id}`, `/trace`, `/csv`, `/pdf`) + `MonthlyReportCsvExport.cs` (BOM UTF-8 + formula neutralization via `ReportCsvWriter`) + `MonthlyReportPdfExport.cs` (PdfSharp + embedded `NotoSans-Regular.ttf`). `MonthlyReportInspectorScopes` enforces class + date window + non-revoked + active `InspectorGrant`; redacts `SupplierContact`. | `MonthlyReportInspectorScopes.UserId` has `DeleteBehavior.Cascade` to `InspectorGrants` (`TKT-02`). |
| Legacy `ReportSnapshot` | Retained separately (`MealEndpoints.MapMealEndpoints`); `ReportDraftPreviewTests.SnapshotAdapterReadsScopedDayAndReportsMissingServing` covers missing-serving disclosure. | Isolated; not used as monthly engine. |

## Open architecture & policy follow-ups

- Do not rewrite existing 30 migrations. Address remaining `OPEN` items (`TKT-01`..`TKT-04` in [Remediation tickets](REMEDIATION-TICKETS.md)) via forward additive changes after team/reviewer sign-off.
