# Monthly report approval contract v1

Approved 2026-12-04 for P3-B01 Slice 2. Hùng and Nam cross-check this contract on the PR against signed BM04; any contradiction requires a reported decision before merge.

- Monthly totals sum unrounded decimal actual-use contributions first. Kcal rounds to 0 decimal places; protein, fat, and carbs round to 1, using `MidpointRounding.AwayFromZero`. Unrounded totals and per-use contributions stay in the frozen document. Rounding version: `monthly-sum-away-from-zero-v1`.
- A null or missing `NutrientVersionId`, any missing mandatory macro, or unsupported nutrition input is `INCOMPLETE`; approval returns 422. No nutrient fallback is inferred.
- A missing or incomplete physical source, including an explicit source gap, blocks approval with HTTP 422 `REPORT_SOURCE_INCOMPLETE`. Nutrient `SourceRef` is never treated as a supplier.
- Approval accepts only the current unrejected Draft with the expected version and input hash. It rechecks the latest serving version, latest settlement, source and nutrient records, and the complete projection in one transaction before freezing the approval document. Concurrent/stale changes return 409.
- The As-Approved document contains exact serving, settlement, source, supplier, nutrient, and actual-use references and values, actor, time, reason, algorithm and rounding versions, plus a SHA-256 hash of its canonical JSON. Reads use only the stored document.
- Historical corrections append successor serving, source, supplier, or nutrient versions. They never rewrite approved IDs, values, or hash. A separately labelled Recomputed artifact is reserved for a later slice.
