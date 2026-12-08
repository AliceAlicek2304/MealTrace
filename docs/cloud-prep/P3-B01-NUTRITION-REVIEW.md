# P3-B01 actual-use nutrition: review & contract status (PR #19 Revision)

Original baseline: `e1a01e614ffec5ab8a5ab433b4f327918b90fbc6` (recovered from `archive/cloud-d-nutrition-fixtures@8e8ee515`).
Reconciled against: Team PR #19 `51212c4d82f4950dce223f4de7408d85a6b2397d` (30 migrations). Original independent Anti D review findings were unavailable and are not invented here.

## Numerical & contract checks vs `51212c4`

- [x] **Unit & density normalization (`F02–F11`, `F24–F25`):** `ServingService.cs:388-410` and `ActualUseNutritionCalculator.cs:29-43` accept `g`, `kg`, `ml`, `l` for actual-use capture, require explicit `GramsPerMl > 0` for `ml`/`l` (`MISSING_DENSITY`), and preserve `400 VALIDATION_ERROR` for `kg`/`l` on recipe lines (`KitchenNutritionV13Tests`).
- [x] **Edible fraction once on gross only (`F05–F07`, `F10–F11`):** `ActualUseNutritionCalculator.cs:45` applies `EdibleFraction` only when `WeightBasis == "gross"`; `edible` ignores `EdibleFraction`.
- [x] **Provenance non-double-counting & source gaps (`F17–F18`):** `ActualUseNutritionCalculator` counts each `IngredientUse` once; `SourceAllocations` balance to `0.001g` (`ReportDraftCalculator.cs:105-107`) without adding calories; `MissingQuantity > 0` sets `HasPhysicalSourceGap=true` (`EXPLICIT_GAP`) and blocks approval with `422 REPORT_SOURCE_INCOMPLETE` (`MonthlyReportRepository.cs:212-214`).
- [x] **Pinned versions, As-Approved immutability & recomputed delta (`F16`):** `ApproveAsync` freezes canonical JSON + SHA-256 `ApprovedHash`; `RecomputeAsync` + `MonthlyReportComparer.Compare` (`MonthlyReportComparer.cs:5-58`) produces separate immutable `MonthlyReportRecomputations` with unrounded `KnownSum` deltas.
- [ ] **Multi-dish denominator (`F01`, `F15` — OPEN / `CONTRACT_MISMATCH`):** `MonthlyReportTotals.SettledPortions` (`MonthlyReportContracts.cs:74`) correctly sums latest per-class/meal settlements (never settlement history), (**no direct test asserts session 20 vs summed 40 or two-dish totals — UNVERIFIED**) **but** `ServedDishPortions` (`line 75`) sums `dish.ServedPortions` across all dishes (`20+20=40` for two dishes in one 20-portion session) and no per-child/per-serving monthly nutrition denominator is defined.
- [x] **Unrounded per-use & single monthly rounding (`F12–F14`):** Signed in `docs/monthly-report-approval-contract-v1.md`: sum unrounded per-use contributions first, round once (`kcal` 0 dp, `protein/fat/carb` 1 dp, `MidpointRounding.AwayFromZero`, `monthly-sum-away-from-zero-v1`). Note: `MonthlyReportComparer` computes deltas on unrounded `KnownSum` — confirm whether UI/PDF displays unrounded or rounded deltas.
- [x] **Explicit null missingness (`F19–F23`):** Missing `FatGPer100G`/`CarbGPer100G`, missing `NutrientVersionId`, and missing `GramsPerMl` stay `null` (`INCOMPLETE`, never `0`). `MonthlyReportCalculator.cs:62-70` keeps `UnroundedTotalIfKnown=null` and `RoundedTotalIfKnown=null` when `UnknownUses > 0`; `ApproveAsync` returns `422 REPORT_NUTRITION_INCOMPLETE` and `RecomputeAsync` returns `422 HISTORICAL_INPUTS_INCOMPLETE`.
- [ ] **Age-group reference comparison (`NOT_IMPLEMENTED` / `NEEDS_DECISION`):** `MonthlyReportRepository.cs:153` hardcodes `"UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE"`. School-approved preschool `NutrientReferenceRange` dataset and monthly age-group scope contract are still pending (cross-ref F/G `TKT-06`).

## Actionable nutrition tickets (do not silently decide)

1. **D-TKT-01 (Medium / Contract):** Reconcile `F01`/`F15` denominator — distinguish session served portions (`20`) from summed `ServedDishPortions` (`40`) and decide whether monthly reports expose per-serving/per-child nutrition.
2. **D-TKT-02 (High / Policy — cross-ref F/G `TKT-06`):** Obtain school-approved preschool `NutrientReferenceRange` dataset (age group, basis, source, version) and replace hardcoded `"UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE"`.
3. **D-TKT-03 (Low / Contract):** Confirm whether `MonthlyReportComparer` deltas remain unrounded `KnownSum` differences (`after.KnownSum - before.KnownSum`) or also expose rounded-total deltas in exports/UI.
