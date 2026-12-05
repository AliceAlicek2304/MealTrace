# P3-B01/B02 report review checklist (PR #19 Revision)

Original baseline: `main@e1a01e614ffec5ab8a5ab433b4f327918b90fbc6` (recovered from `archive/cloud-e-acceptance-matrix@7845f70`).
Reconciled against: Team PR #19 `51212c4d82f4950dce223f4de7408d85a6b2397d` (30 migrations; F/G Draft PR #20 `5986347`). Original independent Anti D/E review findings were unavailable and are not invented here. Use [P3-B01-B02-TEST-MATRIX.md](P3-B01-B02-TEST-MATRIX.md) as the scenario index.

## Review record

| Field | Status at PR #19 `51212c4` (+ F/G PR #20 `5986347`) |
| --- | --- |
| Implementation SHA, migrations & PG version | PR #19 `51212c4`, 30 EF migrations (`20260930031430_InitialCreate`..`20261204122942_MonthlyReportRecomputedInspectorScope`), PostgreSQL 18.6 |
| Approval policy record | Signed in [monthly-report-approval-contract-v1.md](../monthly-report-approval-contract-v1.md) (`2026-12-04`): `422 REPORT_SOURCE_INCOMPLETE`, `422 REPORT_NUTRITION_INCOMPLETE`, `monthly-sum-away-from-zero-v1` |
| 36 scenario reconciliation (`R01`–`R36`) | 21 `IMPLEMENTED_TESTED`, 11 `IMPLEMENTED_UNVERIFIED` (`R02`, `R03`, `R14`, `R18`, `R21`, `R22`, `R27`, `R32`, `R33`, `R34`, `R35`), 3 `CONTRACT_MISMATCH` (`R04`, `R16`, `R28`), 1 `NOT_IMPLEMENTED` (`R36`) |
| WF-06 BM04 ledger (`W06-01`…`W06-06`) | **30/30 BM04 cases `NOT_RUN`**; 22/24 CI mappings `unresolved` (all 5 WF-06 CI cases mapped to candidates, pending owner confirmation & RC `validate.mjs` run) |
| Open Critical/High blockers | F/G `TKT-01`–`TKT-06` + Cloud D `D-TKT-01`..`D-TKT-03` (all tracked; **NO-GO** for release acceptance until closed) |

## Contract and behavior gates (`51212c4`)

- [ ] **Monthly draft/revision (`R01`, `R05–R09` tested; `R02`/`R03` partial):** Implemented & PG-tested (`MonthlyDraft_FrozenAggregationLifecycleAndConflicts`). `R02` lacks the settlement `30` vs history `48` assertion; `R03` lacks reversed-period HTTP status and no-rows assertions (`IMPLEMENTED_UNVERIFIED`). Note `R04`: empty-serving draft returns `201 INCOMPLETE` (per leader policy) rather than `422`; approval returns `422`. Note `F15`: `ServedDishPortions` sums dish portions (`40`) rather than session served count (`20`).
- [x] **Approval (`R10–R13`, `R15`, `R29`):** Admin-only, atomic version/hash recheck, `422 REPORT_SOURCE_INCOMPLETE`, `422 REPORT_NUTRITION_INCOMPLETE`, `409 STALE_INPUTS`. Open: `R14` 2-approver race PG test (`IMPLEMENTED_UNVERIFIED`) and `TKT-03` 12-table `LOCK TABLE IN SHARE MODE`.
- [ ] **Frozen As-Approved & DB immutability (`R16–R18`, `R25`):** Reads/exports use frozen `CanonicalPayloadJson` + SHA-256 verification (`R17`, `R25` `IMPLEMENTED_TESTED`). `R18` is `IMPLEMENTED_UNVERIFIED`: independent replay from persisted frozen inputs and stored rules has not been demonstrated. **OPEN (`R16` / `TKT-02` / `TKT-04`):** `MonthlyReportDraftVersions`/`MonthlyReportDraftEvents` lack DB triggers, `DRAFT` delete trigger returns `NEW`, composite FK missing, and historical `Cascade` FKs remain.
- [ ] **Recomputed comparison (`R19–R22`):** Separate immutable `MonthlyReportRecomputations`, nutrient (`R19`) and supplier-only (`R20`) recomputes PG-tested (`MonthlySlice3_RecomputeFrozenExportsAndInspectorScope`). **OPEN:** `R21` serving/source recompute test and `R22` distinct `validAt < knownAt` test (`IMPLEMENTED_UNVERIFIED`), `ClientRequestId` retry idempotency (`TKT-01`), and preschool age-group `NutrientReferenceRange` (`UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE`, `D-TKT-02`/`TKT-06`).
- [x] **Physical provenance (`R23–R24`):** Dish→use→600/400 dated source-entry versions→supplier revisions verified on PG; `SourceRef` never treated as physical delivery; legacy `ReportSnapshot` isolated (`SnapshotAdapterReadsScopedDayAndReportsMissingServing`).
- [ ] **Exports (`R25–R28`):** Frozen CSV (UTF-8 BOM, formula neutralization, `ReportCsvWriterTests` 12/12) and PDF (PdfSharp + `NotoSans-Regular.ttf`) implemented; `SupplierContact` redacted. **OPEN:** `R27` manual visual multipage Vietnamese PDF inspection (`NOT_RUN`), `R28` unapproved export returns `404` vs P3 §7 `409` (`CONTRACT_MISMATCH`).
- [x] **Authorization (`R29–R31`):** Admin workflow; Inspector grant-scoped read/trace/CSV/PDF (`MonthlyReportInspectorScopes`), revocation & out-of-scope `403` PG-tested; Kitchen/Teacher/Parent `403`, anonymous `401` (F/G PR #20 `471e008` also removed `"admin"` fallback → `401`).

## Database, restore and evidence gates (`51212c4`)

- [ ] **Migrations (`R32–R33`):** 30 migrations reconciled (`ServingPhoto` + `PostPhotoReconciliation` + Monthly 28–30); `.github/workflows/backend-ci.yml:83-99` (`CI-Script/PG`) verifies fresh `dotnet ef database update` + `__EFMigrationsHistory` diff, and local `P3-PR18-Migration-Reconciliation` rehearsed upgrade, **but** no xUnit test ID exists in `51212c4` (`IMPLEMENTED_UNVERIFIED`). Future fixes (`TKT-01`/`02`/`04`) must be forward additive `#31+`.
- [ ] **Backup/restore (`R34`):** Local single-laptop rehearsal (`mealtrace_demo_laptop_1`) passed (`P3-B03-Acceptance`); 4 remaining laptop restores & release-SHA sign-off still open.
- [ ] **Fault injection & concurrency (`R14`, `R35`):** `R15` serving-correction barrier tested on PG; `R14` 2-approver barrier test and `R35` midway-abort fault-injection PG test not yet added.
- [ ] **3-year performance & BM04 sign-off (`R36`):** Staging 3-year benchmark (`<=10s`), 12-story owner demos, FE/Flutter CI (`TKT-05`), 22 owner mapping confirmations & BM04 §6–§8 reviewer sign-off (`TKT-06`) remain **OPEN** (`30/30 BM04 NOT_RUN`).

## Review outcome

**`NOT_READY_FOR_RELEASE_ACCEPTANCE`** (engineering core implemented and xUnit-verified for 21/36 scenarios; `30/30 BM04 NOT_RUN`; close `TKT-01`–`TKT-06`, `D-TKT-01`–`D-TKT-03`, `R02`/`R03`/`R14`/`R18`/`R21`/`R22`/`R27`/`R28`/`R32–R36` before RC sign-off).
