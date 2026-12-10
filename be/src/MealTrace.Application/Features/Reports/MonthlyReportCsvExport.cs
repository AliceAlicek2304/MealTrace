using System.Globalization;
using System.Text;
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
        IReadOnlyDictionary<Guid, string>? ingredientNames = null,
        IReadOnlyDictionary<Guid, string>? classNames = null)
    {
        var scope = payload.Projection.Scope;
        var period = $"{scope.PeriodStart:dd/MM/yyyy} - {scope.PeriodEnd:dd/MM/yyyy}";
        var headers = new[]
        {
            "Loại dòng", "Kỳ báo cáo", "Ngày ăn", "Lớp", "Bữa ăn",
            "Nguyên liệu / Chỉ tiêu", "Số lượng", "Đơn vị", "Nhà cung cấp",
            "Ngày phiếu nguồn", "Số lô / Chứng từ", "Kcal", "Đạm (g)",
            "Béo (g)", "Carb (g)", "Trạng thái / Ghi chú", "Mã kiểm tra (SHA-256)"
        };

        static string Nfc(string? value) => string.IsNullOrEmpty(value) ? string.Empty : value.Normalize(NormalizationForm.FormC);
        static string MealName(string value) => value switch
        {
            "Breakfast" => "Bữa sáng",
            "Lunch" => "Bữa trưa",
            "Snack" or "AfternoonSnack" => "Bữa phụ",
            _ => value
        };
        static string ViewName(string value) => value switch
        {
            "AS_APPROVED" => "Bản đã duyệt (AS_APPROVED)",
            "RECOMPUTED" => "Bản tính lại (RECOMPUTED)",
            _ => value
        };
        static string StatusName(string value) => value switch
        {
            "COMPLETE" => "Đầy đủ",
            "INCOMPLETE" => "Thiếu dữ liệu",
            _ => value
        };
        static string WeightBasisName(string value) => value switch
        {
            "gross" => "khối lượng thô",
            "edible" => "khối lượng ăn được",
            _ => value
        };
        static string NutrientName(string value) => value switch
        {
            "kcal" => "Năng lượng (kcal)",
            "proteinG" => "Đạm (g)",
            "fatG" => "Chất béo (g)",
            "carbG" => "Carbohydrate (g)",
            _ => value
        };
        static string FormatDateTime(DateTimeOffset value) =>
            value.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm 'UTC+7'", CultureInfo.InvariantCulture);

        string ClassLabel(Guid classId) =>
            classNames is not null && classNames.TryGetValue(classId, out var name) && !string.IsNullOrWhiteSpace(name)
                ? name : classId.ToString();

        string IngredientLabel(DraftUseLine use) =>
            !string.IsNullOrWhiteSpace(use.IngredientName)
                ? use.IngredientName!
                : ingredientNames is not null && ingredientNames.TryGetValue(use.IngredientId, out var name) && !string.IsNullOrWhiteSpace(name)
                    ? name : use.IngredientId.ToString();

        var rows = new List<IReadOnlyList<Cell>>();
        Cell[] Row(string rowType, string? mealDate = null, string? classLabel = null, string? mealType = null,
            string? item = null, decimal? quantity = null, string? unit = null, string? supplier = null,
            string? refDate = null, string? lotOrDoc = null, decimal? kcal = null, decimal? protein = null,
            decimal? fat = null, decimal? carb = null, string? note = null) =>
        [
            Cell.Text(Nfc(rowType)),
            Cell.Text(Nfc(period)),
            Cell.Text(Nfc(mealDate)),
            Cell.Text(Nfc(classLabel)),
            Cell.Text(Nfc(mealType)),
            Cell.Text(Nfc(item)),
            Cell.Number(quantity),
            Cell.Text(Nfc(unit)),
            Cell.Text(Nfc(supplier)),
            Cell.Text(Nfc(refDate)),
            Cell.Text(Nfc(lotOrDoc)),
            Cell.Number(kcal),
            Cell.Number(protein),
            Cell.Number(fat),
            Cell.Number(carb),
            Cell.Text(Nfc(note)),
            Cell.Text(Nfc(hash))
        ];

        var auditParts = new List<string>
        {
            $"Trạng thái: {StatusName(payload.CompletenessStatus)}",
            $"Thuật toán: {payload.AlgorithmVersion}",
            $"Làm tròn: {roundingVersion ?? "Chưa có"}",
            $"{(view == "AS_APPROVED" ? "Người duyệt" : "Người tính lại")}: {actor} ({FormatDateTime(eventAt)})"
        };
        if (view == "RECOMPUTED" && (!string.IsNullOrWhiteSpace(approvedBy) || approvedAt is not null))
            auditParts.Add($"Duyệt gốc: {approvedBy ?? "Chưa có"}{(approvedAt is { } a ? $" ({FormatDateTime(a)})" : "")}");
        if (!string.IsNullOrWhiteSpace(approvedHash)) auditParts.Add($"Mã duyệt gốc: {approvedHash}");
        if (!string.IsNullOrWhiteSpace(reason)) auditParts.Add($"Lý do: {reason}");
        if (validAt is not null || knownAt is not null)
            auditParts.Add($"Hiệu lực: {(validAt is { } v ? FormatDateTime(v) : "Chưa có")} | Ghi nhận đến: {(knownAt is { } k ? FormatDateTime(k) : "Chưa có")}");
        if (!string.IsNullOrWhiteSpace(referenceStatus)) auditParts.Add($"Tham chiếu: {referenceStatus}");

        var totalPortions = payload.Totals.SettledPortions ?? payload.Totals.ServedDishPortions;
        rows.Add(Row("Tổng hợp",
            item: ViewName(view),
            quantity: totalPortions,
            unit: totalPortions is not null ? "suất" : null,
            kcal: payload.Totals.Kcal.RoundedTotalIfKnown,
            protein: payload.Totals.ProteinG.RoundedTotalIfKnown,
            fat: payload.Totals.FatG.RoundedTotalIfKnown,
            carb: payload.Totals.CarbG.RoundedTotalIfKnown,
            note: string.Join(" | ", auditParts)));

        foreach (var meal in payload.Projection.Meals)
        {
            var mealDate = meal.Date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            var classLabel = ClassLabel(meal.ClassId);
            var mealLabel = MealName(meal.MealType);
            var dishPortions = meal.Serving is null ? (decimal?)null : meal.Serving.Dishes.Sum(d => d.ServedPortions);
            rows.Add(Row("Bữa ăn",
                mealDate: mealDate,
                classLabel: classLabel,
                mealType: mealLabel,
                item: $"Suất đã chốt v{meal.PinnedSettlement?.Version.ToString() ?? "—"} · Hồ sơ phục vụ v{meal.Serving?.Version.ToString() ?? "—"}",
                quantity: dishPortions,
                unit: dishPortions is not null ? "suất" : null,
                note: meal.Serving is null ? "Chưa ghi nhận hồ sơ phục vụ" : $"Số món: {meal.Serving.Dishes.Count}"));

            foreach (var use in meal.Serving?.Dishes.SelectMany(x => x.IngredientUses) ?? [])
            {
                var ingredientLabel = IngredientLabel(use);
                var noteParts = new List<string> { $"Cơ sở: {WeightBasisName(use.WeightBasis)}" };
                if (use.Nutrition is { } nutrition)
                {
                    noteParts.Add($"/100g: {nutrition.KcalPer100G?.ToString("0.##", CultureInfo.InvariantCulture) ?? "—"} kcal, " +
                        $"{nutrition.ProteinPer100G?.ToString("0.##", CultureInfo.InvariantCulture) ?? "—"}g đạm, " +
                        $"{nutrition.FatPer100G?.ToString("0.##", CultureInfo.InvariantCulture) ?? "—"}g béo, " +
                        $"{nutrition.CarbPer100G?.ToString("0.##", CultureInfo.InvariantCulture) ?? "—"}g carb");
                    noteParts.Add($"Hệ số ăn được: {nutrition.EdibleFraction?.ToString("0.##", CultureInfo.InvariantCulture) ?? "—"}");
                }
                if (use.MissingQuantity is > 0)
                    noteParts.Add($"Thiếu {use.MissingQuantity.Value.ToString("0.##", CultureInfo.InvariantCulture)} {use.Unit}" +
                        (string.IsNullOrWhiteSpace(use.MissingReason) ? "" : $" ({use.MissingReason})"));

                rows.Add(Row("Dinh dưỡng",
                    mealDate: mealDate,
                    classLabel: classLabel,
                    mealType: mealLabel,
                    item: ingredientLabel,
                    quantity: use.Quantity,
                    unit: use.Unit,
                    lotOrDoc: use.NutrientVersionId?.ToString(),
                    kcal: use.Nutrition?.Kcal,
                    protein: use.Nutrition?.ProteinG,
                    fat: use.Nutrition?.FatG,
                    carb: use.Nutrition?.CarbG,
                    note: string.Join(" | ", noteParts)));

                foreach (var allocation in use.Allocations)
                {
                    var lotDoc = $"Lô: {allocation.Source?.LotRef ?? "Chưa ghi"}; Chứng từ: {allocation.Source?.DeliveryRef ?? "Chưa ghi"}";
                    rows.Add(Row("Truy xuất nguồn",
                        mealDate: mealDate,
                        classLabel: classLabel,
                        mealType: mealLabel,
                        item: ingredientLabel,
                        quantity: allocation.Quantity,
                        unit: allocation.Unit,
                        supplier: allocation.Source?.SupplierName ?? "Chưa rõ",
                        refDate: allocation.Source?.ReferenceDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                        lotOrDoc: lotDoc,
                        note: allocation.Source?.SourceReason));
                }
            }
        }

        if (view == "RECOMPUTED" && comparison is not null)
        {
            foreach (var delta in comparison.NutrientDeltas)
                rows.Add(Row("Chênh lệch",
                    item: NutrientName(delta.Nutrient),
                    quantity: delta.Delta,
                    note: $"Đã duyệt: {delta.Approved.ToString(CultureInfo.InvariantCulture)} | " +
                        $"Tính lại: {delta.Recomputed.ToString(CultureInfo.InvariantCulture)} | " +
                        $"Chênh lệch: {delta.Delta.ToString(CultureInfo.InvariantCulture)}"));
            foreach (var diff in comparison.InputDifferences)
                rows.Add(Row("Chênh lệch",
                    classLabel: diff.ClassId is { } cid ? ClassLabel(cid) : null,
                    item: diff.Kind,
                    note: $"Đã duyệt: {diff.ApprovedValue ?? "Chưa có"} | " +
                        $"Tính lại: {diff.RecomputedValue ?? "Chưa có"}" +
                        (string.IsNullOrWhiteSpace(diff.Reason) ? "" : $" | Lý do: {diff.Reason}")));
        }

        return ReportCsvWriter.WriteUtf8(headers, rows);
    }
}
