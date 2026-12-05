# P3-B01 Additive PostgreSQL Schema Comparison (PR #19 Revision)

**Status:** IMPLEMENTED IN PR #19 (`51212c4`) using a snapshot-centric normalized-head variant (closer to Design B than Design A). **Migrations 23–30 already merged/reconciled; never edit existing migration IDs or historical FKs.**

## What PR #19 actually built (Migrations 28–30)

1. `20261203202310_MonthlyReportDraft.cs`: `MonthlyReports`, `MonthlyReportDraftVersions`, `MonthlyReportDraftEvents`.
2. `20261204054238_MonthlyReportApproval.cs`: `MonthlyReports.State` (`CK_MonthlyReports_State IN ('DRAFT','APPROVED')`), `MonthlyReportApprovals`, triggers `monthly_report_approval_immutable` and `monthly_report_state_immutable`.
3. `20261204122942_MonthlyReportRecomputedInspectorScope.cs`: `MonthlyReportRecomputations` (with trigger `monthly_report_recomputation_immutable`) and `MonthlyReportInspectorScopes`.

| Design A (original RFC) vs Actual PR #19 | Observed state in `51212c4` | Classification |
| --- | --- | --- |
| `MonthlyReports.SchoolId uuid NOT NULL` | Omitted; single-school-per-DB (`F-H2`). | **FIXED** |
| `MonthlyReportInputs` normalized node rows + `FrozenDisplay` | Omitted; canonical JSON stored once per version/approval/recomputation in `text` column (`F-H1`). | **STALE** (bloat avoided); relational `ON DELETE RESTRICT` to referenced serving/source/settlement rows missing -> **`TKT-04`** |
| `MonthlyReportApprovals` & `MonthlyReportRecomputations` DB immutability triggers | Implemented (`BEFORE UPDATE OR DELETE`, SQLSTATE `23514`) + EF `PrepareEnrollments` guard. | **FIXED** (for Approvals/Recomputations) |
| `MonthlyReportDraftVersions` & `MonthlyReportDraftEvents` DB immutability triggers | Guarded in EF `PrepareEnrollments` only (`MealTraceDbContext.cs:165-167`); **no PostgreSQL `BEFORE UPDATE OR DELETE` trigger** (`F-C2`). | **OPEN** -> **`TKT-02`** |
| `MonthlyReports` head immutability | `mealtrace_approved_report_immutable` blocks changes when `OLD."State" = 'APPROVED'`; in `DRAFT` state, `BEFORE DELETE` returns `NEW` (`NULL`), silently no-oping deletes, and `UPDATE` can mutate `ScopeJson`/`ScopeHash`/`ClientRequestId` (`F-C2`). | **OPEN** -> **`TKT-02`** |
| Cross-report FKs in `MonthlyReportApprovals` | Uses separate FKs (`MonthlyReportId`, `DraftVersionId`) instead of composite FK `(MonthlyReportId, DraftVersionId)` -> `MonthlyReportDraftVersions(MonthlyReportId, Id)` (`F-C2`). | **OPEN** -> **`TKT-02`** |
| `MonthlyReportEvents` `Operation` & `Recomputations.EventId` | `MonthlyReportDraftEvents` only stores `REJECTED`; `MonthlyReportRecomputations` has no `EventId` FK or `ClientRequestId` (`F-C1`, `F-H3`). | **OPEN** -> **`TKT-01` / `TKT-02`** |
| `DeleteBehavior.Cascade` audit on historical FKs | Still present on `MonthlyReportInspectorScopes -> InspectorGrants`, `RecipeIngredient`, `RecipeVersion -> Recipe`, `IngredientVersion -> Ingredient`, `ReportSnapshot -> MealDay/PortionSettlement`, `SettlementAcknowledgement -> MealDay`, `SettlementStudent -> PortionSettlement`, `PortionSettlement -> MealDay`, `MenuDish -> RecipeVersion` (`F-H4`). | **OPEN** -> **`TKT-04`** |
| `pgcrypto.digest` vs app SHA-256 | Uses .NET `SHA256.HashData` on canonical UTF-8 `text` JSON (`F-H5`). | **FIXED** |

## Migration baseline verified in `51212c4`

- Total migrations: **30** (`20260930031430_InitialCreate` through `20261204122942_MonthlyReportRecomputedInspectorScope`), including `20261129120000_ServingVersionGraph`, `20261130192444_ServingGraphIntegrityConstraints`, `20261202122951_ServingPhotoEvidence`, and `20261203000000_ServingGraphPostPhotoReconciliation`.
- `.github/workflows/backend-ci.yml:83-99` executes `dotnet ef database update` against private PG18 and diffs `__EFMigrationsHistory` against all 30 migration files. Local isolated PG18 verification on `codex/fg-revision-pr19` confirmed all 30 migrations apply cleanly and `8/8` `ReportDraftMigratedPostgresTests` pass.
- Any future schema closure (`TKT-01`, `TKT-02`, `TKT-04`) **must** be a forward additive migration (`#31+`) after review; never alter existing migration files or historical FKs in place.
