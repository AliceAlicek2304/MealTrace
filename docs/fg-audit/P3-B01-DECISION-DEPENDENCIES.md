# P3-B01 Decision and Dependency Register (PR #19 Revision)

**Baseline:** PR #19 (`51212c4d82f4950dce223f4de7408d85a6b2397d`) + branch `codex/fg-revision-pr19`.

## Reconciliation of Independent Review Critical/High Findings

| ID | Summary | Status vs `51212c4` | Evidence / action |
| --- | --- | --- | --- |
| `F-C1` | `Create Draft` idempotency + `Recompute` request key | **OPEN** | `MonthlyReport.ClientRequestId` added on Create, **but** nullable & no unique `ScopeHash`; `RecomputeAsync` lacks `ClientRequestId` (`TKT-01`). |
| `F-C2` | DB triggers (`DraftVersions`/`DraftEvents`), `DRAFT` trigger bug, composite FKs | **OPEN** | Triggers exist on `Approvals`/`Recomputations`/`APPROVED` state; missing on `DraftVersions`/`DraftEvents` & composite `(MonthlyReportId, DraftVersionId)` FK (`TKT-02`). |
| `F-C3` | Concurrency 12-table `LOCK TABLE` & wrapped `40001`/`40P01` | **OPEN** *(partial fix)* | Direct/wrapped `40001`/`40P01` -> `409` + fail-closed `401` JWT actor resolution fixed in `ReportDraftEndpoints.cs` (`codex/fg-revision-pr19`, `3/3` `ReportDraftEndpointTests` + `8/8` `ReportDraftMigratedPostgresTests` PASS on isolated PG18); 12-table `LOCK TABLE IN SHARE MODE` stays `TKT-03`. |
| `F-H1` | DDL A `MonthlyReportInputs` 3× bloat | **STALE** | PR #19 omitted `MonthlyReportInputs` (stores single canonical `text` JSON per version/approval/recompute); retention FKs tracked in `TKT-04`. |
| `F-H2` | `SchoolId uuid NOT NULL` multi-tenant conflict | **FIXED** | `MonthlyReports` omits `SchoolId`, matching single-school DB. |
| `F-H3` | `Operation` key & `Recomputations.EventId` FK | **OPEN** | `MonthlyReportRecomputations` has no `EventId` FK (`TKT-01` / `TKT-02`). |
| `F-H4` | Pre-existing `Cascade` FKs + `InspectorScope` Cascade | **OPEN** | Verified in `MealTraceDbContextModelSnapshot.cs` (`TKT-04`). |
| `F-H5` | `Submit vN` mismatch, `pgcrypto`, `tzdbVersion` | **FIXED** | `State IN ('DRAFT','APPROVED')`, `REJECTED` event, .NET SHA-256 on `text` JSON. |
| `G-C1` | Missing BM04 validator & CI migrations (`e1a01e6`) | **STALE** *(CI gap)* | Validator & CI migrations exist at `51212c4`; `backend-ci.yml` skip gate & validator run added on `codex/fg-revision-pr19`; FE/Flutter CI stays `TKT-05`. |
| `G-C2` | BM04 `mapping.json` unresolved & SQLite-vs-PG trap | **OPEN** *(hardened)* | `mapping.json` candidates + `requiresPostgres` + `backing: "postgres"` gate (`W02-01`/`W02-04` marked `backing: "fake"` non-qualifying) + `ci-trx-gate.mjs` (`--min-passed 200`, 10 cross-workflow PG tests, trusted-root TRX confinement) added on `codex/fg-revision-pr19`; 22/24 owner confirmations & `137d4bd` integration stay `TKT-06`. |
| `G-H1` | `W06-01`/`W06-06` misclassifications, 1-project TRX, FE `.test.ts` glob | **STALE** | Corrected in updated Cloud G artifacts. |
| `G-H2` | Linux CI migration step & `pull_request` merge-SHA guard | **OPEN** *(fixed)* | Linux CI migration fixed in `51212c4`; strict lowercase `eventName` allowlist (rejecting missing/unknown/uppercase/`pull_request_target`) & `pull_request` `checkoutSha` guard added to `validate.mjs` on `codex/fg-revision-pr19` (`38/38` `validate.test.mjs` PASS). |
| `G-H3` | Source-gap 422, migration #25 vs Serving Photo, age ref / BM04 §6–§8 | **NEEDS_DECISION** | 422 `REPORT_SOURCE_INCOMPLETE` and migration reconciliation (`20261203000000_ServingGraphPostPhotoReconciliation`) are **FIXED**; age-group reference data (`UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE`), BM04 §6–§8 sign-off, and `137d4bd` integration remain open (`TKT-05`, `TKT-06`). |

## Decision status summary

- **FIXED / CLOSED (`D01`–`D04`, `D06`, `D09`, `D13`, `D14`, `D15`, `D16`):** Implemented in PR #19 (`51212c4`) and [Monthly report approval contract v1](../monthly-report-approval-contract-v1.md), including `MonthlyReportInspectorScopes` (with `TKT-02` Cascade fix pending).
- **OPEN / NEEDS_DECISION (`D08`, `D10`–`D12`):** Preschool age-group `NutrientReferenceRange` dataset, BM04 §6–§8 sign-off, 22 owner mapping confirmations, `137d4bd` PG test integration, and DB/concurrency tickets `TKT-01`–`TKT-06` in [Remediation tickets](REMEDIATION-TICKETS.md).
