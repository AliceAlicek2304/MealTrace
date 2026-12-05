using MealTrace.Application.Features.Reports.Draft;
using Cell = MealTrace.Application.Features.Reports.ReportCsvWriter.Cell;

namespace MealTrace.Application.Features.Reports;

public static class MonthlyReportCsvExport
{
    public static byte[] Write(string view, string hash, string actor, DateTimeOffset eventAt,
        MonthlyReportPayload payload, string? referenceStatus = null,
        string? approvedBy = null, DateTimeOffset? approvedAt = null,
        string? approvedHash = null)
    {
        var scope = payload.Projection.Scope;
        var headers = new[] { "view", "kind", "periodStart", "periodEnd", "classId", "mealType",
            "mealDate", "ingredientUseId", "sourceVersionId", "supplierRevisionId", "supplierName",
            "sourceReason", "quantity", "unit", "kcal", "proteinG", "fatG", "carbG",
            "actor", "eventAt", "hash", "referenceStatus", "approvedBy", "approvedAt", "approvedHash" };
        var rows = new List<IReadOnlyList<Cell>>();
        Cell[] Row(string kind, string? classId = null, string? mealType = null, string? mealDate = null,
            string? useId = null, string? sourceId = null, string? supplierId = null,
            string? supplierName = null, string? sourceReason = null, decimal? quantity = null,
            string? unit = null, decimal? kcal = null, decimal? protein = null,
            decimal? fat = null, decimal? carb = null) =>
        [
            Cell.Text(view), Cell.Text(kind), Cell.Text(scope.PeriodStart.ToString("yyyy-MM-dd")),
            Cell.Text(scope.PeriodEnd.ToString("yyyy-MM-dd")), Cell.Text(classId), Cell.Text(mealType),
            Cell.Text(mealDate), Cell.Text(useId), Cell.Text(sourceId), Cell.Text(supplierId),
            Cell.Text(supplierName), Cell.Text(sourceReason), Cell.Number(quantity), Cell.Text(unit),
            Cell.Number(kcal), Cell.Number(protein), Cell.Number(fat), Cell.Number(carb),
            Cell.Text(actor), Cell.Text(eventAt.ToUniversalTime().ToString("O")), Cell.Text(hash),
            Cell.Text(referenceStatus), Cell.Text(approvedBy),
            Cell.Text(approvedAt?.ToUniversalTime().ToString("O")), Cell.Text(approvedHash)
        ];
        rows.Add(Row("TOTAL", kcal: payload.Totals.Kcal.RoundedTotalIfKnown,
            protein: payload.Totals.ProteinG.RoundedTotalIfKnown,
            fat: payload.Totals.FatG.RoundedTotalIfKnown,
            carb: payload.Totals.CarbG.RoundedTotalIfKnown));
        foreach (var meal in payload.Projection.Meals)
        {
            rows.Add(Row("MEAL", meal.ClassId.ToString(), meal.MealType,
                meal.Date.ToString("yyyy-MM-dd")));
            foreach (var use in meal.Serving?.Dishes.SelectMany(x => x.IngredientUses) ?? [])
            {
                rows.Add(Row("NUTRIENT_INPUT", meal.ClassId.ToString(), meal.MealType,
                    meal.Date.ToString("yyyy-MM-dd"), use.Id.ToString(),
                    kcal: use.Nutrition?.Kcal, protein: use.Nutrition?.ProteinG,
                    fat: use.Nutrition?.FatG, carb: use.Nutrition?.CarbG));
                foreach (var allocation in use.Allocations)
                    rows.Add(Row("SOURCE_TRACE", meal.ClassId.ToString(), meal.MealType,
                        meal.Date.ToString("yyyy-MM-dd"), use.Id.ToString(),
                        allocation.SourceEntryVersionId.ToString(),
                        allocation.Source?.SupplierRevisionId.ToString(),
                        allocation.Source?.SupplierName, allocation.Source?.SourceReason,
                        allocation.Quantity, allocation.Unit));
            }
        }
        return ReportCsvWriter.WriteUtf8(headers, rows);
    }
}
