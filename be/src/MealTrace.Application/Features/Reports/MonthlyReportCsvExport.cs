using System.Globalization;
using MealTrace.Application.Features.Reports.Draft;
using Cell = MealTrace.Application.Features.Reports.ReportCsvWriter.Cell;

namespace MealTrace.Application.Features.Reports;

public static class MonthlyReportCsvExport
{
    public static byte[] Write(string view, string hash, string actor, DateTimeOffset eventAt,
        MonthlyReportPayload payload, string? referenceStatus = null,
        string? approvedBy = null, DateTimeOffset? approvedAt = null,
        string? approvedHash = null, string? reason = null,
        DateTimeOffset? validAt = null, DateTimeOffset? knownAt = null,
        MonthlyReportComparison? comparison = null, string? roundingVersion = null,
        IReadOnlyDictionary<Guid, string>? classNames = null)
    {
        var scope = payload.Projection.Scope;
        var headers = new[] { "view", "kind", "periodStart", "periodEnd", "classId", "mealType",
            "mealDate", "servingVersionId", "pinnedSettlementId", "latestSettlementId",
            "ingredientUseId", "nutrientVersionId", "weightBasis", "sourceVersionId",
            "supplierRevisionId", "supplierName", "referenceDate", "lotRef", "sourceReason",
            "quantity", "unit", "kcal", "proteinG", "fatG", "carbG",
            "kcalPer100G", "proteinPer100G", "fatPer100G", "carbPer100G",
            "edibleFraction", "gramsPerMl", "grossGrams", "densityApplied", "edibleGrams",
            "algorithmVersion", "roundingVersion",
            "actor", "eventAt", "hash", "referenceStatus", "approvedBy", "approvedAt", "approvedHash",
            "reason", "validAt", "knownAt", "comparisonKind", "approvedValue", "recomputedValue", "delta",
            "classNameCurrent", "ingredientName", "deliveryRef", "settledPortions",
            "mealLevelServedPortions", "mealLevelServedPortionsStatus", "servedDishPortions", "dishCount" };
        string? ClassName(Guid classId) =>
            classNames is not null && classNames.TryGetValue(classId, out var name) && !string.IsNullOrWhiteSpace(name)
                ? name : null;
        static string? SnapshotIngredientName(DraftUseLine use) =>
            string.IsNullOrWhiteSpace(use.IngredientName) ? null : use.IngredientName;

        var rows = new List<IReadOnlyList<Cell>>();
        Cell[] Row(string kind, string? classId = null, string? mealType = null, string? mealDate = null,
            string? servingVersionId = null, string? pinnedSettlementId = null, string? latestSettlementId = null,
            string? useId = null, string? nutrientVersionId = null, string? weightBasis = null,
            string? sourceId = null, string? supplierId = null, string? supplierName = null,
            string? referenceDate = null, string? lotRef = null, string? sourceReason = null,
            decimal? quantity = null, string? unit = null, decimal? kcal = null, decimal? protein = null,
            decimal? fat = null, decimal? carb = null, string? comparisonKind = null,
            string? approvedValue = null, string? recomputedValue = null, decimal? delta = null,
            ActualUseNutritionResult? nutrition = null,
            string? classNameCurrent = null, string? ingredientName = null, string? deliveryRef = null,
            int? settledPortions = null, int? mealLevelServedPortions = null,
            string? mealLevelServedPortionsStatus = null, int? servedDishPortions = null,
            int? dishCount = null) =>
        [
            Cell.Text(view), Cell.Text(kind), Cell.Text(scope.PeriodStart.ToString("yyyy-MM-dd")),
            Cell.Text(scope.PeriodEnd.ToString("yyyy-MM-dd")), Cell.Text(classId), Cell.Text(mealType),
            Cell.Text(mealDate), Cell.Text(servingVersionId), Cell.Text(pinnedSettlementId),
            Cell.Text(latestSettlementId), Cell.Text(useId), Cell.Text(nutrientVersionId),
            Cell.Text(weightBasis), Cell.Text(sourceId), Cell.Text(supplierId),
            Cell.Text(supplierName), Cell.Text(referenceDate), Cell.Text(lotRef),
            Cell.Text(sourceReason), Cell.Number(quantity), Cell.Text(unit),
            Cell.Number(kcal), Cell.Number(protein), Cell.Number(fat), Cell.Number(carb),
            Cell.Number(nutrition?.KcalPer100G), Cell.Number(nutrition?.ProteinPer100G),
            Cell.Number(nutrition?.FatPer100G), Cell.Number(nutrition?.CarbPer100G),
            Cell.Number(nutrition?.EdibleFraction), Cell.Number(nutrition?.GramsPerMl),
            Cell.Number(nutrition?.GrossGrams), Cell.Number(nutrition?.DensityApplied),
            Cell.Number(nutrition?.EdibleGrams), Cell.Text(payload.AlgorithmVersion),
            Cell.Text(roundingVersion),
            Cell.Text(actor), Cell.Text(eventAt.ToUniversalTime().ToString("O")), Cell.Text(hash),
            Cell.Text(referenceStatus), Cell.Text(approvedBy),
            Cell.Text(approvedAt?.ToUniversalTime().ToString("O")), Cell.Text(approvedHash),
            Cell.Text(reason), Cell.Text(validAt?.ToUniversalTime().ToString("O")),
            Cell.Text(knownAt?.ToUniversalTime().ToString("O")), Cell.Text(comparisonKind),
            Cell.Text(approvedValue), Cell.Text(recomputedValue), Cell.Number(delta),
            Cell.Text(classNameCurrent), Cell.Text(ingredientName), Cell.Text(deliveryRef),
            Cell.Number(settledPortions), Cell.Number(mealLevelServedPortions),
            Cell.Text(mealLevelServedPortionsStatus), Cell.Number(servedDishPortions),
            Cell.Number(dishCount)
        ];
        rows.Add(Row("TOTAL", kcal: payload.Totals.Kcal.RoundedTotalIfKnown,
            protein: payload.Totals.ProteinG.RoundedTotalIfKnown,
            fat: payload.Totals.FatG.RoundedTotalIfKnown,
            carb: payload.Totals.CarbG.RoundedTotalIfKnown,
            settledPortions: payload.Totals.SettledPortions,
            servedDishPortions: payload.Totals.ServedDishPortions));
        foreach (var meal in payload.Projection.Meals)
        {
            var servingId = meal.Serving?.Id.ToString();
            var pinnedSettlementId = meal.PinnedSettlement?.Id.ToString();
            var latestSettlementId = meal.LatestSettlement?.Id.ToString();
            var classNameCurrent = ClassName(meal.ClassId);
            var settledPortions = meal.LatestSettlement is { ClassId: { } scId } && scId == meal.ClassId
                ? meal.LatestSettlement.Count
                : (int?)null;
            var servedDishPortions = meal.Serving is null
                ? (int?)null
                : meal.Serving.Dishes.Sum(d => d.ServedPortions);
            var dishCount = meal.Serving is null
                ? (int?)null
                : meal.Serving.Dishes.Count;
            rows.Add(Row("MEAL", meal.ClassId.ToString(), meal.MealType,
                meal.Date.ToString("yyyy-MM-dd"), servingId, pinnedSettlementId, latestSettlementId,
                classNameCurrent: classNameCurrent,
                settledPortions: settledPortions,
                mealLevelServedPortions: meal.MealLevelServedPortions,
                mealLevelServedPortionsStatus: meal.MealLevelServedPortionsStatus,
                servedDishPortions: servedDishPortions,
                dishCount: dishCount));
            foreach (var use in meal.Serving?.Dishes.SelectMany(x => x.IngredientUses) ?? [])
            {
                var ingredientName = SnapshotIngredientName(use);
                rows.Add(Row("NUTRIENT_INPUT", meal.ClassId.ToString(), meal.MealType,
                    meal.Date.ToString("yyyy-MM-dd"), servingId, pinnedSettlementId, latestSettlementId,
                    use.Id.ToString(), use.NutrientVersionId?.ToString(), use.WeightBasis,
                    quantity: use.Quantity, unit: use.Unit,
                    kcal: use.Nutrition?.Kcal, protein: use.Nutrition?.ProteinG,
                    fat: use.Nutrition?.FatG, carb: use.Nutrition?.CarbG,
                    nutrition: use.Nutrition,
                    classNameCurrent: classNameCurrent,
                    ingredientName: ingredientName));
                foreach (var allocation in use.Allocations)
                    rows.Add(Row("SOURCE_TRACE", meal.ClassId.ToString(), meal.MealType,
                        meal.Date.ToString("yyyy-MM-dd"), servingId, pinnedSettlementId, latestSettlementId,
                        use.Id.ToString(), use.NutrientVersionId?.ToString(), use.WeightBasis,
                        allocation.SourceEntryVersionId.ToString(),
                        allocation.Source?.SupplierRevisionId.ToString(),
                        allocation.Source?.SupplierName,
                        allocation.Source?.ReferenceDate.ToString("yyyy-MM-dd"),
                        allocation.Source?.LotRef,
                        allocation.Source?.SourceReason,
                        allocation.Quantity, allocation.Unit,
                        classNameCurrent: classNameCurrent,
                        ingredientName: ingredientName,
                        deliveryRef: allocation.Source?.DeliveryRef));
            }
        }
        if (view == "RECOMPUTED" && comparison is not null)
        {
            foreach (var delta in comparison.NutrientDeltas)
                rows.Add(Row("NUTRIENT_DELTA",
                    comparisonKind: delta.Nutrient,
                    approvedValue: delta.Approved.ToString(CultureInfo.InvariantCulture),
                    recomputedValue: delta.Recomputed.ToString(CultureInfo.InvariantCulture),
                    delta: delta.Delta));
            foreach (var diff in comparison.InputDifferences)
                rows.Add(Row("INPUT_DIFFERENCE",
                    classId: diff.ClassId?.ToString(),
                    useId: diff.InputId.ToString(),
                    sourceReason: diff.Reason,
                    comparisonKind: diff.Kind,
                    approvedValue: diff.ApprovedValue,
                    recomputedValue: diff.RecomputedValue,
                    classNameCurrent: diff.ClassId is { } cid ? ClassName(cid) : null));
        }
        return ReportCsvWriter.WriteUtf8(headers, rows);
    }
}
