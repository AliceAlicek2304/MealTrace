# P3-B03 Release Risk Register (PR #19 Revision)

**Baseline:** PR #19 (`51212c4d82f4950dce223f4de7408d85a6b2397d`) + `codex/fg-revision-pr19`.

## Status of release blockers

| Risk | Status at `51212c4` + `codex/fg-revision-pr19` | Remaining gate |
| --- | --- | --- |
| R1: 30/24 BM04 attestation | **MITIGATED (tooling + CI skip gate):** `validate.mjs` + `trx.mjs` + `ci-trx-gate.mjs` exist and run in `backend-ci.yml`; 24/24 CI cases now list candidate tests, **but** 22/24 remain `mappingState: "unresolved"` and FE/Flutter CI jobs are absent (`TKT-05`). | Confirm all 24 CI mappings (`TKT-06`), wire FE/Flutter CI (`TKT-05`), collect RC manifest (`validate.mjs` exit 0). |
| R2: Migration path unproven | **FIXED IN PR #19:** 30 migrations reconciled (including `20261202122951_ServingPhotoEvidence` and `20261203000000_ServingGraphPostPhotoReconciliation`); `backend-ci.yml` applies migrations to private PG18 and diffs `__EFMigrationsHistory`; `ReportDraftMigratedPostgresTests` runs on migrated `public`. | Keep future schema fixes (`TKT-01`, `TKT-02`, `TKT-04`) strictly additive `#31+`; never rewrite existing migrations. |
| R3: Missing source/report/photo workflows | **FIXED IN PR #19** (`MonthlyReportDraft`, `MonthlyReportApproval`, `MonthlyReportRecomputedInspectorScope`, `ServingPhotoEvidence`, `REPORT_SOURCE_INCOMPLETE`). **Remaining operational risks:** DB triggers missing on `DraftVersions`/`DraftEvents`, `DRAFT` delete trigger bug, `LOCK TABLE` 12-table contention, missing recompute `ClientRequestId`, `Cascade` paths. | Close `TKT-01`..`TKT-04` before final RC freeze. |
| R4: FE & Flutter/Android device obligations | **OPEN:** `fe` (`npm test`/`npm run build`, covering `*.test.ts` and `*.test.tsx`) and `mobile` (`flutter analyze`/`flutter test`) are still absent from `.github/workflows/backend-ci.yml`; physical device `W05-05`/`W05-06` and staging `W01-05`/`W03-04` logs are **UNKNOWN**. | Wire FE/Flutter CI (`TKT-05`) and execute 6 non-CI manual/device checks. |
| R5: Policy & BM04 commitment ambiguity | **PARTIALLY FIXED:** 422 `REPORT_SOURCE_INCOMPLETE` and nutrition/Inspector policies are **FIXED** in code & [contract v1](../monthly-report-approval-contract-v1.md). **Still `NEEDS_DECISION`:** preschool age-group `NutrientReferenceRange` dataset (`UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE`) and BM04 §6/§7 vs §8 formal reviewer sign-off (`TKT-06`). | Obtain written reviewer disposition & school reference data. |
| R6: BM02 High closure & NFR-06 3-year performance | **OPEN:** `LOCK TABLE ... IN SHARE MODE` across 12 tables in `ApproveAsync`/`RecomputeAsync` (`TKT-03`) poses contention risk under NFR-06 (`<=10s` monthly report on 3-year data); 13 BM02 High dispositions & staging 3-year run (`W06-06`) remain unverified here. | Replace 12-table `LOCK TABLE` (`TKT-03`), run 3-year benchmark & record BM02 sign-off. |

## Evidence integrity checks (`validate.mjs` + `ci-trx-gate.mjs`)

- **Enforced automatically on `codex/fg-revision-pr19`:**
  - `ci-trx-gate.mjs` confines `--trx`/`MEALTRACE_CI_TRX` to `cwd`/`RUNNER_TEMP`, enforces `--min-passed 200`, blocks unexpected `SKIPPED` (`PostgresFact` skip) and `FAILED`/`BLOCKED` rows in `backend.trx`, allows only `BackendBaselineTests.CaptureWorkflowPostgresBaseline`, and requires 10 cross-workflow `[PostgresFact]` tests (WF-01..WF-06) to pass.
  - `validate.mjs` confines paths against traversal/hardlinks/symlinks, enforces artifact SHA-256 & claim reconciliation, requires lowercase `eventName` in `['push','workflow_dispatch','release','pull_request']` (rejecting missing/unknown/uppercase/`pull_request_target`) and `checkoutSha === releaseSha` in release mode, and enforces `requiresPostgres` cases to map at least one `backing: "postgres"` `backend` test (`W02-01`/`W02-04` fake-backed cannot be confirmed).
- **Residual manual collector responsibility:** `validate.mjs` verifies offline file digests and provenance consistency, not GitHub API authenticity or `git merge-base --is-ancestor` against local git history; operator must verify run URL & commit ancestry at RC sign-off.
