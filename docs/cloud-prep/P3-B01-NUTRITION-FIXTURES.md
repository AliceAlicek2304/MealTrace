# P3-B01 actual-use nutrition fixtures (PR #19 Revision)

Original baseline: fork `main@e1a01e614ffec5ab8a5ab433b4f327918b90fbc6` (recovered from `archive/cloud-d-nutrition-fixtures@8e8ee515`).
Reconciled against: Team PR #19 `51212c4d82f4950dce223f4de7408d85a6b2397d` (30 migrations; F/G ref PR #20 `5986347`).

## Contract key and implemented rules (`51212c4`)

- **C1 (Actual-use & monthly calculation — IMPLEMENTED):** `ActualUseNutritionCalculator.Calculate` (`be/src/MealTrace.Application/Features/Reports/Draft/ActualUseNutritionCalculator.cs`) accepts `g`, `kg`, `ml`, `l` (trimmed, case-insensitive), converts `kg→1000g` and `l→1000ml`, requires explicit `GramsPerMl > 0` for `ml`/`l` (`MISSING_DENSITY`), applies `EdibleFraction` once for `gross` only, returns unrounded `(Kcal, ProteinG, FatG, CarbG)`, and preserves `null` for missing `FatGPer100G`/`CarbGPer100G` (`UNKNOWN_FAT`/`UNKNOWN_CARBOHYDRATE`, `Status="INCOMPLETE"`).
- **C2 (Unit grammar split — IMPLEMENTED):** Recipe lines (`IngredientService`/`RecipeService`) still allow only `g`/`ml` (`400 VALIDATION_ERROR` on unit mismatch; `422 UNIT_CONVERSION_MISSING` / `NUTRIENT_DATA_MISSING`). Actual-use capture (`ServingService.cs:388-410`) and `ReportDraftCalculator.cs:125-133` accept `g`, `kg`, `ml`, `l` with `0.001g`/`0.001ml` balance tolerance.
- **C3 (Provenance & source gaps — IMPLEMENTED):** `SourceAllocations` reconcile provenance without adding calories; `MissingQuantity` sets `HasPhysicalSourceGap=true` (`EXPLICIT_GAP`) without subtracting food quantity. Approval blocks any source gap with `422 REPORT_SOURCE_INCOMPLETE` (`MonthlyReportRepository.cs:208-214`).
- **C4 (Monthly aggregation, rounding & comparison — IMPLEMENTED with open denominator/age-ref items):** `MonthlyReportCalculator.Calculate` (`MonthlyReportContracts.cs:54-87`) and `docs/monthly-report-approval-contract-v1.md` sum unrounded contributions first (`KnownSum`), then round once (`kcal` 0 dp, `protein/fat/carb` 1 dp, `MidpointRounding.AwayFromZero`, `monthly-sum-away-from-zero-v1`) only when `UnknownUses == 0 && !missingActualUses` (otherwise `UnroundedTotalIfKnown=null`, `RoundedTotalIfKnown=null`). Approval blocks incomplete nutrition with `422 REPORT_NUTRITION_INCOMPLETE` (`MonthlyReportRepository.cs:215-219`). `MonthlyReportComparer.Compare` computes deltas on unrounded `KnownSum`. Age-group comparison is hardcoded `"UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE"` (`MonthlyReportRepository.cs:153`).

`A=(100,6,1.6,8)`, `B=(200,10,5,20)` per 100 g edible; `Nf=(100,6,null,8)`, `Nc=(100,6,1.6,null)`, `Nfc=(100,6,null,null)`. Numeric tuples are exact unrounded decimals unless monthly rounded totals are also noted.

## 25 fixtures (F01–F25 reconciled against `51212c4`)

| ID | Inputs (actual use unless noted) | Formula and exact expected `e g → V` | Classification (`51212c4`) & evidence |
| --- | --- | --- | --- |
| F01 | 1000 g edible, A1, one dish, 20 dish portions | `e=1000`; `10×A` → **(1000,60,16,80)**; 50 kcal per dish portion | **NEEDS_DECISION** — Whole-dish `(1000,60,16,80)` **SUPPORTED** (`CloudDNutritionFixtureTests`), but per-dish-portion `50 kcal` monthly display has no signed denominator contract. |
| F02 | 250 g edible, A1 | `e=250`; `2.5×A` → **(250,15,4,20)** | **SUPPORTED** — `ActualUseNutritionCalculator.cs:32,55-58`; `CloudDNutritionFixtureTests`. |
| F03 | 1.25 kg edible, A1 | `e=1250`; `12.5×A` → **(1250,75,20,100)** | **SUPPORTED** — `ServingService.cs:393`, `ActualUseNutritionCalculator.cs:33`; `CloudDNutritionFixtureTests`. |
| F04 | 0.075 kg edible, A1 | `e=75`; `0.75×A` → **(75,4.5,1.2,6)** | **SUPPORTED** — `ActualUseNutritionCalculator.cs:33`; `CloudDNutritionFixtureTests`. |
| F05 | 500 g **gross**, A1, `f=0.8` | `e=400`; `4×A` → **(400,24,6.4,32)** | **SUPPORTED** — `ActualUseNutritionCalculator.cs:45`; `CloudDNutritionFixtureTests`. |
| F06 | 1 kg gross, A1, `f=0.6` | `e=600`; `6×A` → **(600,36,9.6,48)** | **SUPPORTED** — `ActualUseNutritionCalculator.cs:33,45`; `CloudDNutritionFixtureTests`. |
| F07 | 2 kg **edible**, A1, version has `f=0.6` | `e=2000` (no fraction); `20×A` → **(2000,120,32,160)** | **SUPPORTED** — `ActualUseNutritionCalculator.cs:45` ignores `f` for `edible`; `CloudDNutritionFixtureTests`. |
| F08 | 500 ml edible, A1, explicit `d=0.9` | `e=450`; `4.5×A` → **(450,27,7.2,36)** | **SUPPORTED** — `ActualUseNutritionCalculator.cs:34-40`; `CloudDNutritionFixtureTests`. |
| F09 | 2 l edible, A1, explicit `d=0.9` | `e=1800`; `18×A` → **(1800,108,28.8,144)** | **SUPPORTED** — `ServingService.cs:394`, `ActualUseNutritionCalculator.cs:35-40`; `CloudDNutritionFixtureTests`. |
| F10 | 500 ml gross, A1, explicit `d=1.2`, `f=0.75` | `e=450`; `4.5×A` → **(450,27,7.2,36)** | **SUPPORTED** — `ActualUseNutritionCalculator.cs:34-45`; `CloudDNutritionFixtureTests`. |
| F11 | 1.5 l gross, A1, explicit `d=0.8`, `f=0.5` | `e=600`; `6×A` → **(600,36,9.6,48)** | **SUPPORTED** — `ActualUseNutritionCalculator.cs:35-45`; `CloudDNutritionFixtureTests`. |
| F12 | 333.333 g edible, A1 | `e=333.333`; exact **(333.333,19.99998,5.333328,26.66664)**; monthly rounded **(333,20.0,5.3,26.7)** | **SUPPORTED** — Unrounded in `ActualUseNutritionCalculator.cs:55-58`; rounded once in `MonthlyReportCalculator.cs:62-70` (`monthly-sum-away-from-zero-v1`); `CloudDNutritionFixtureTests`. |
| F13 | Three uses of A1: 100 g, 200 g, 300 g edible | sum → **(600,36,9.6,48)** | **SUPPORTED** — `MonthlyReportCalculator.cs:57-78`; `CloudDNutritionFixtureTests`. |
| F14 | Same dish, A1 600 g + B1 400 g edible | `6×A+4×B` → **(1400,76,29.6,128)** | **SUPPORTED** — `MonthlyReportCalculator.cs:57-78`; `CloudDNutritionFixtureTests`. |
| F15 | One session, two dishes × 20 dish portions: A1 1000 g + B1 500 g edible | Food sum **(2000,110,41,180)**; session served count expected **20**, not 40 | **CONTRACT_MISMATCH** — Food sum `(2000,110,41,180)` & `SettledPortions=20` supported, **but** `MonthlyReportTotals.ServedDishPortions` (`MonthlyReportContracts.cs:75`) sums dish portions (`20+20=40`) with no separate session served count or per-child nutrition denominator. |
| F16 | 1000 g edible; frozen A1 vs recomputed B1 | As-Approved **(1000,60,16,80)**; recomputed **(2000,100,50,200)**; delta **(+1000,+40,+34,+120)** | **SUPPORTED** — `MonthlyReportRepository.ApproveAsync`/`RecomputeAsync` + `MonthlyReportComparer.Compare` (`MonthlyReportComparer.cs:5-58`, unrounded `KnownSum` delta); `CloudDNutritionFixtureTests`. |
| F17 | A1 1000 g edible, allocations 600 g + 400 g | `e=1000` once → **(1000,60,16,80)**; balance `600+400=1000` | **SUPPORTED** — `ReportDraftCalculator.cs:93-113`, `ActualUseNutritionCalculator.cs:50-59`; `CloudDNutritionFixtureTests`. |
| F18 | A1 1000 g edible, allocation 600 g + explicit gap 400 g | `e=1000` → **(1000,60,16,80)**; `EXPLICIT_GAP`; approval `422 REPORT_SOURCE_INCOMPLETE` | **SUPPORTED** — `ActualUseNutritionCalculator.cs:13`, `MonthlyReportRepository.cs:212-214`; `CloudDNutritionFixtureTests`, `ReportDraftMigratedPostgresTests.MonthlyApproval_ValidationRbacImmutableDocumentAndCorrections`. |
| F19 | 250 g edible, pinned Nf (fat missing) | **(250,15,null,20)** (`UNKNOWN_FAT`, `INCOMPLETE`) | **SUPPORTED** — `ActualUseNutritionCalculator.cs:46-59`, `MonthlyReportCalculator.cs:62-70` (`FatG.RoundedTotalIfKnown=null`), `MonthlyReportRepository.cs:215-219` (`422 REPORT_NUTRITION_INCOMPLETE`); `CloudDNutritionFixtureTests`. |
| F20 | 250 g edible, pinned Nc (carb missing) | **(250,15,4,null)** (`UNKNOWN_CARBOHYDRATE`, `INCOMPLETE`) | **SUPPORTED** — Same evidence as F19; `CloudDNutritionFixtureTests`. |
| F21 | 250 g edible, pinned Nfc (fat & carb missing) | **(250,15,null,null)** (`UNKNOWN_FAT`, `UNKNOWN_CARBOHYDRATE`) | **SUPPORTED** — Same evidence as F19; `CloudDNutritionFixtureTests`. |
| F22 | 1000 g edible, pinned A1; recompute has no effective nutrient version | Pinned **(1000,60,16,80)**; recomputed all-null (`MISSING_NUTRIENT_VERSION`), never `(0,0,0,0)` | **SUPPORTED** — `ActualUseNutritionCalculator.cs:14-15`; `MonthlyReportRepository.RecomputeAsync:144-145` returns `422 HISTORICAL_INPUTS_INCOMPLETE` (recipe endpoint returns `422 NUTRIENT_DATA_MISSING`); `CloudDNutritionFixtureTests`. |
| F23 | 500 ml edible, A1, `gramsPerMl=null` | `e` undefined; all-null (`MISSING_DENSITY`, `INCOMPLETE`) | **SUPPORTED** — `ActualUseNutritionCalculator.cs:36-37`; `ApproveAsync` returns `422 REPORT_NUTRITION_INCOMPLETE` (recipe endpoint returns `422 UNIT_CONVERSION_MISSING`); `CloudDNutritionFixtureTests`. |
| F24 | 1 kg edible submitted as a **current recipe line** (`g` ingredient) | Recipe validation `400 VALIDATION_ERROR`; actual-use accepts `kg` | **SUPPORTED** — `RecipeService` rejects unit mismatch (`KitchenNutritionV13Tests.CreateRecipeValidatesLinesAndMissingNutrientData`); `ServingService` accepts `kg`. |
| F25 | 1 l edible (`d=0.9`) submitted as a **current recipe line** (`ml` ingredient) | Recipe validation `400 VALIDATION_ERROR`; actual-use accepts `l` | **SUPPORTED** — `RecipeService` rejects unit mismatch (`KitchenNutritionV13Tests.CreateRecipeValidatesLinesAndMissingNutrientData`); `ServingService` accepts `l`. |

## Summary counts (`51212c4`)

- **SUPPORTED:** 23 (`F02`–`F14`, `F16`–`F25`)
- **CONTRACT_MISMATCH:** 1 (`F15` — `ServedDishPortions` sums dish portions `40` vs session served count `20`; no per-child denominator)
- **NOT_IMPLEMENTED:** 0 fixture rows (cross-cutting: preschool age-group `NutrientReferenceRange` comparison hardcoded `UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE`)
- **NEEDS_DECISION:** 1 (`F01` — per-dish-portion monthly display denominator; plus cross-cutting age-group reference dataset and rounded vs unrounded delta display policy)
