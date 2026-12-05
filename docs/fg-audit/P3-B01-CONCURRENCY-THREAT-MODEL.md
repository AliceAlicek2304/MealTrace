# P3-B01 Concurrency and Adversarial Threat Model (PR #19 Revision)

**Status:** UPDATED TO PR #19 (`51212c4`) + `codex/fg-revision-pr19` endpoint hardening. Seven `[PostgresFact]` migrated PostgreSQL test cases (8 tests total in [ReportDraftMigratedPostgresTests.cs](../../be/tests/MealTrace.Api.Tests/ReportDraftMigratedPostgresTests.cs)) passed 8/8 on isolated PG18 on `codex/fg-revision-pr19`; architectural `LOCK TABLE ... IN SHARE MODE` contention and `RecomputeAsync` idempotency remain open tickets.

## Actual concurrency implementation in `51212c4`

| Operation | Isolation & locking in `MonthlyReportRepository.cs` | Observed gap / classification |
| --- | --- | --- |
| `CreateAsync` | `RepeatableRead` (PG), `ClientRequestId` unique index + `ScopeHash` check + `23505` recovery (`lines 22-53`). | **Partial:** `ClientRequestId` nullable and `ScopeHash` non-unique -> duplicate active drafts possible (`TKT-01`). |
| `ReviseAsync` / `RejectAsync` | `RepeatableRead` (PG) + `SELECT ... FOR UPDATE` on `MonthlyReports` + `ExecuteUpdateAsync` CAS on `CurrentVersion`/`State='DRAFT'`. | `ReportDraftEndpoints.cs` missed `DbUpdateException` wrapping `40001`/`40P01` (**fixed on `codex/fg-revision-pr19`**). |
| `ApproveAsync` | `ReadCommitted` + **`LOCK TABLE` on 12 core tables `IN SHARE MODE`** (`lines 189-193`) + `FOR UPDATE` on `MonthlyReports` + full input/payload rehash + `ExecuteUpdateAsync` CAS + `MonthlyReportApproval` insert. | **OPEN (`TKT-03`):** locking 12 school-wide operational tables in `SHARE` mode blocks concurrent kitchen/serving/source/settlement writes across the whole school and creates deadlock/NFR-06 risk; no server-side `40001`/`40P01` retry loop. `DbUpdateException` 409 mapping **fixed on `codex/fg-revision-pr19`**. |
| `RecomputeAsync` | `ReadCommitted` + **`LOCK TABLE` on 12 core tables `IN SHARE MODE`** (`lines 118-122`) + temporal read + insert `MonthlyReportRecomputation`. | **OPEN (`TKT-01`, `TKT-03`):** same 12-table `SHARE` lock contention; no `ClientRequestId` idempotency for lost-response retry. |

## Adversarial review status (Critical/High items vs `51212c4`)

| Failure mode | Status at `51212c4` + `codex/fg-revision-pr19` | Evidence / remaining ticket |
| --- | --- | --- |
| 1. Version mixing during draft/approve/recompute | **MITIGATED IN PR #19** (`RepeatableRead` in `ReadAsync`/`CreateAsync`/`ReviseAsync`; 12-table `LOCK TABLE` in `ApproveAsync`/`RecomputeAsync`). | `ReportDraftMigratedPostgresTests.MigratedPublicPreview_AuthorizationLineageSourcesAndSnapshot` & `MonthlyApproval_SerializesConcurrentServingCorrection` test barriers on PG; replace 12-table `LOCK TABLE` with `SERIALIZABLE` + predicate check (`TKT-03`). |
| 2. Stale approval after correction or v2 revision | **FIXED IN PR #19** (`ExpectedVersion`, `InputsHash`, live rehash check `STALE_INPUTS`). | Covered by `MonthlyApproval_ValidationRbacImmutableDocumentAndCorrections`. |
| 3. Missing physical source approved via `SourceRef` | **FIXED IN PR #19** (`422 REPORT_SOURCE_INCOMPLETE`). | Covered by `MonthlyApproval_ValidationRbacImmutableDocumentAndCorrections`. |
| 4. Null macro converted to zero | **FIXED IN PR #19** (`422 REPORT_NUTRITION_INCOMPLETE`, null propagates). | Covered by `MonthlyApproval_ValidationRbacImmutableDocumentAndCorrections` (`missingMacroPin`). |
| 5. Unauthorized access / Inspector approval / JWT `sub` | **FIXED IN PR #19 + `codex/fg-revision-pr19`** (`MonthlyReportReadEndpoints` + `ReportDraftEndpoints` Admin-only; `TryActor` resolves JWT `"sub"`/`NameIdentifier` and fails closed with `401` when missing — unsafe `"admin"` fallback removed). | Covered by `MonthlySlice3_RecomputeFrozenExportsAndInspectorScope` + `ReportDraftEndpointTests` (3/3 PASS). |
| 6. Direct SQL changes approved bytes or deletes draft history | **PARTIALLY FIXED / OPEN** (`MonthlyReportApprovals`, `MonthlyReportRecomputations`, `MonthlyReports` when `APPROVED` have DB triggers; `MonthlyReportDraftVersions`/`MonthlyReportDraftEvents` lack DB triggers; `DRAFT` delete trigger returns `NEW`). | `TKT-02` in [Remediation tickets](REMEDIATION-TICKETS.md). |
| 7. Direct/wrapped `40001`/`40P01` leaks 500 from `SaveChangesAsync` | **FIXED ON `codex/fg-revision-pr19`** (`IsTransientConcurrencyConflict` in `ReportDraftEndpoints.cs` walks full inner-exception chain for `40001`/`40P01` -> `409`). | Covered by `ReportDraftEndpointTests` (3/3 PASS). |
| 8. Duplicate drafts (`ClientRequestId == null`) / duplicate recomputations on retry | **OPEN** | `TKT-01` in [Remediation tickets](REMEDIATION-TICKETS.md). |
| 9. Historical FK cascades / missing relational retention FKs | **OPEN** (`Cascade` on `MonthlyReportInspectorScopes -> InspectorGrants`, `RecipeVersion`, `RecipeIngredient`, `ReportSnapshot`, `SettlementAcknowledgement`, `SettlementStudent`). | `TKT-04` in [Remediation tickets](REMEDIATION-TICKETS.md). |
