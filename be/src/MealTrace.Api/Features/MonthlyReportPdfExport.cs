using System.Globalization;
using System.Text;
using MealTrace.Application.Features.Reports.Draft;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace MealTrace.Api.Features;

public static class MonthlyReportPdfExport
{
    private static readonly object FontResolverLock = new();
    private static readonly NotoFontResolver SharedFontResolver = new();

    private sealed class NotoFontResolver : IFontResolver
    {
        private static readonly byte[] Font = LoadFont();
        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
            familyName == "MealTrace Noto" ? new FontResolverInfo("mealtrace-noto", isBold, isItalic) : null;
        public byte[]? GetFont(string faceName) => faceName == "mealtrace-noto" ? Font : null;
        private static byte[] LoadFont()
        {
            using var input = typeof(NotoFontResolver).Assembly.GetManifestResourceStream(
                "MealTrace.Api.Fonts.NotoSans-Regular.ttf")
                ?? throw new InvalidOperationException("Embedded Vietnamese PDF font is missing.");
            using var output = new MemoryStream();
            input.CopyTo(output);
            return output.ToArray();
        }
    }

    public static void EnsureFontResolver()
    {
        if (GlobalFontSettings.FontResolver is not null) return;
        lock (FontResolverLock)
        {
            GlobalFontSettings.FontResolver ??= SharedFontResolver;
        }
    }

    public static byte[] Write(string view, string hash, string actor, DateTimeOffset eventAt,
        MonthlyReportPayload payload, string? reason = null,
        DateTimeOffset? validAt = null, DateTimeOffset? knownAt = null,
        string? referenceStatus = null, string? approvedBy = null,
        DateTimeOffset? approvedAt = null, string? approvedHash = null,
        MonthlyReportComparison? comparison = null, string? roundingVersion = null)
    {
        EnsureFontResolver();
        using var pdf = new PdfDocument();
        var body = new XFont("MealTrace Noto", 9, XFontStyleEx.Regular);
        var title = new XFont("MealTrace Noto", 15, XFontStyleEx.Regular);
        var heading = new XFont("MealTrace Noto", 11, XFontStyleEx.Regular);
        XGraphics? gfx = null;
        const double left = 42, right = 553, bottom = 784, line = 13;
        double y = 0;
        int pageNumber = 0;
        string? activeHeader = null;
        double[]? activeWidths = null;

        void NewPage()
        {
            gfx?.Dispose();
            var page = pdf.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            gfx = XGraphics.FromPdfPage(page);
            pageNumber++;
            y = 48;
            gfx.DrawString("MealTrace  |  BÁO CÁO BỮA ĂN BÁN TRÚ", body, XBrushes.Black,
                new XRect(left, 22, right - left, 15), XStringFormats.TopLeft);
            gfx.DrawLine(XPens.LightGray, left, 40, right, 40);
            if (activeHeader is not null && activeWidths is not null)
                DrawCells(activeHeader.Split('|'), activeWidths, true);
        }
        void Space(double height = 7)
        {
            if (y + height > bottom) NewPage();
            y += height;
        }
        List<string> Wrap(string? value, double width)
        {
            var result = new List<string>();
            var normalized = (value ?? "unknown").Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n').Replace("\t", "    ", StringComparison.Ordinal);
            foreach (var paragraph in normalized.Split('\n'))
            {
                var current = new StringBuilder();
                foreach (var element in StringInfo.GetTextElementEnumerator(paragraph).AsEnumerable())
                {
                    if (current.Length > 0 && gfx!.MeasureString(current.ToString() + element, body).Width > width)
                    {
                        result.Add(current.ToString());
                        current.Clear();
                    }
                    current.Append(element);
                }
                result.Add(current.ToString());
            }
            return result;
        }
        void Text(string value, XFont? face = null)
        {
            face ??= body;
            foreach (var part in Wrap(value, right - left))
            {
                if (y + line > bottom) NewPage();
                gfx!.DrawString(part, face, XBrushes.Black,
                    new XRect(left, y, right - left, line), XStringFormats.TopLeft);
                y += line;
            }
        }
        void Section(string value)
        {
            activeHeader = null;
            activeWidths = null;
            if (y + 50 > bottom) NewPage();
            Space(9);
            Text(value, heading);
            Space(4);
        }
        void DrawCells(string[] values, double[] widths, bool header = false, bool[]? numeric = null)
        {
            var columns = values.Select((value, index) => Wrap(value, widths[index] - 12)).ToArray();
            var maxLines = columns.Max(c => c.Count);
            var offset = 0;
            while (offset < maxLines)
            {
                var count = Math.Min(maxLines - offset, Math.Max(1, (int)((bottom - y - 8) / line)));
                if (count == 0 || y + count * line + 8 > bottom)
                {
                    NewPage();
                    continue;
                }
                var height = count * line + 8;
                if (header)
                    gfx!.DrawRectangle(XBrushes.WhiteSmoke, left, y, right - left, height);
                double x = left;
                for (var c = 0; c < widths.Length; c++)
                {
                    var cell = string.Join("\n", columns[c].Skip(offset).Take(count));
                    var lines = cell.Split('\n');
                    for (var j = 0; j < lines.Length; j++)
                        gfx!.DrawString(lines[j], body, XBrushes.Black,
                            new XRect(x + 5, y + 4 + j * line, widths[c] - 10, line),
                            numeric?[c] == true ? XStringFormats.TopRight : XStringFormats.TopLeft);
                    x += widths[c];
                    if (c < widths.Length - 1) gfx!.DrawLine(XPens.LightGray, x, y, x, y + height);
                }
                gfx!.DrawLine(XPens.LightGray, left, y + height, right, y + height);
                y += height;
                offset += count;
                if (offset < maxLines) NewPage();
            }
        }
        void Table(string[] headers, double[] widths)
        {
            activeHeader = string.Join("|", headers);
            activeWidths = widths;
            if (y + 25 > bottom) NewPage();
            else DrawCells(headers, widths, true);
        }
        void EndTable() { activeHeader = null; activeWidths = null; Space(4); }
        static string N(decimal? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "unknown";
        static string D(DateTimeOffset? value) => value?.ToUniversalTime().ToString("O") ?? "unknown";

        NewPage();
        var scope = payload.Projection.Scope;
        Text("BÁO CÁO BỮA ĂN BÁN TRÚ", title);
        Space(5);
        Text($"Loại: {view}  |  Kỳ: {scope.PeriodStart:yyyy-MM-dd} – {scope.PeriodEnd:yyyy-MM-dd}");
        Text($"Phạm vi lớp (mã): {string.Join(", ", scope.ClassIds)}");
        Text($"Bữa ăn: {string.Join(", ", scope.MealTypes)}");

        Section("I. Tổng hợp suất ăn và dinh dưỡng");
        var summaryWidths = new[] { 340d, 171d };
        Table(["Chỉ tiêu", "Giá trị"], summaryWidths);
        DrawCells(["Số suất đã chốt (theo lớp)", payload.Totals.SettledPortions?.ToString() ?? "unknown"], summaryWidths, numeric: [false, true]);
        DrawCells(["Số suất thực tế (tổng theo món, không phải số trẻ)", payload.Totals.ServedDishPortions?.ToString() ?? "unknown"], summaryWidths, numeric: [false, true]);
        DrawCells(["Năng lượng (kcal)", N(payload.Totals.Kcal.RoundedTotalIfKnown)], summaryWidths, numeric: [false, true]);
        DrawCells(["Protein (g)", N(payload.Totals.ProteinG.RoundedTotalIfKnown)], summaryWidths, numeric: [false, true]);
        DrawCells(["Chất béo (g)", N(payload.Totals.FatG.RoundedTotalIfKnown)], summaryWidths, numeric: [false, true]);
        DrawCells(["Carbohydrate (g)", N(payload.Totals.CarbG.RoundedTotalIfKnown)], summaryWidths, numeric: [false, true]);
        DrawCells(["Trạng thái đầy đủ dữ liệu", payload.CompletenessStatus], summaryWidths);
        EndTable();

        Section("II. Chi tiết truy xuất nguồn gốc");
        var traceWidths = new[] { 140d, 86d, 138d, 147d };
        foreach (var meal in payload.Projection.Meals)
        {
            Text($"{meal.Date:yyyy-MM-dd}  |  Lớp {meal.ClassId}  |  Bữa {meal.MealType}", heading);
            Text($"MealDay {meal.MealDayId}; serving {meal.Serving?.Id}; settlement đã ghim {meal.PinnedSettlement?.Id}; settlement mới nhất {meal.LatestSettlement?.Id}");
            Table(["Nguyên liệu / món (mã)", "Số lượng", "Nhà cung cấp", "Chứng từ / lô"], traceWidths);
            foreach (var dish in meal.Serving?.Dishes ?? [])
            {
                DrawCells([$"Món {dish.Id}; recipe {dish.ActualRecipeVersionId}", $"Suất món: {dish.ServedPortions}", "—", "—"], traceWidths);
                foreach (var use in dish.IngredientUses)
                {
                    var ingredient = $"Nguyên liệu {use.IngredientId}; input {use.Id}";
                    var quantity = $"{N(use.Quantity)} {use.Unit}";
                    if (use.Allocations.Count == 0)
                        DrawCells([ingredient, quantity, "unknown", "unknown"], traceWidths);
                    foreach (var allocation in use.Allocations)
                        DrawCells([ingredient, $"{N(allocation.Quantity)} {allocation.Unit}",
                            allocation.Source?.SupplierName ?? "unknown",
                            $"Ngày {allocation.Source?.ReferenceDate.ToString("yyyy-MM-dd") ?? "unknown"}; lô {allocation.Source?.LotRef ?? "unknown"}; source {allocation.SourceEntryVersionId}"], traceWidths);
                    EndTable();
                    Text($"NutrientVersion {use.NutrientVersionId}; weight basis {use.WeightBasis}; quantity {quantity}; thiếu {N(use.MissingQuantity)} ({use.MissingReason ?? "unknown"}); source status {use.SourceStatus}; nutrition status {use.NutritionStatus}");
                    foreach (var allocation in use.Allocations)
                    {
                        var source = allocation.Source;
                        Text($"Allocation {allocation.Id}; source entry {source?.SourceEntryId}; version {allocation.SourceEntryVersionId} (v{source?.Version}); prior {source?.SourcePriorVersionId}; recorded {D(source?.SourceRecordedAt)}");
                        Text($"Source quantity {N(source?.SourceQuantity)} {source?.SourceUnit ?? "unknown"}; reason {source?.SourceReason ?? "unknown"}; delivery {source?.DeliveryRef ?? "unknown"}");
                        Text($"Supplier {source?.SupplierId}; revision {source?.SupplierRevisionId} (v{source?.SupplierVersion}); prior {source?.SupplierPriorVersionId}; recorded {D(source?.SupplierRecordedAt)}; reference {source?.SupplierReference ?? "unknown"}; reason {source?.SupplierReason ?? "unknown"}");
                    }
                    if (use.Nutrition is { } nutrition)
                    {
                        Text($"Factors / 100g: kcal {N(nutrition.KcalPer100G)}; protein {N(nutrition.ProteinPer100G)}; fat {N(nutrition.FatPer100G)}; carb {N(nutrition.CarbPer100G)}; edible fraction {N(nutrition.EdibleFraction)}; grams/ml {N(nutrition.GramsPerMl)}");
                        Text($"Weights: gross {N(nutrition.GrossGrams)}g; density {N(nutrition.DensityApplied)}; edible {N(nutrition.EdibleGrams)}g");
                        Text($"Contribution: kcal {N(nutrition.Kcal)}; protein {N(nutrition.ProteinG)}g; fat {N(nutrition.FatG)}g; carb {N(nutrition.CarbG)}g");
                    }
                    Table(["Nguyên liệu / món (mã)", "Số lượng", "Nhà cung cấp", "Chứng từ / lô"], traceWidths);
                }
            }
            EndTable();
            Space(5);
        }
        if (payload.Projection.Meals.Count == 0) Text("Không có bữa ăn trong frozen payload.");

        if (view == "RECOMPUTED")
        {
            Section("III. So sánh tái tính");
            if (comparison is not null)
            {
                var compareWidths = new[] { 160d, 117d, 117d, 117d };
                Table(["Nutrient", "As-Approved", "Recomputed", "Delta"], compareWidths);
                foreach (var delta in comparison.NutrientDeltas)
                    DrawCells([delta.Nutrient, N(delta.Approved), N(delta.Recomputed), N(delta.Delta)],
                        compareWidths, numeric: [false, true, true, true]);
                EndTable();
                Text("Thay đổi đầu vào", heading);
                foreach (var diff in comparison.InputDifferences)
                    Text($"{diff.Kind}; input {diff.InputId}; class {diff.ClassId}; approved {diff.ApprovedValue ?? "unknown"} → recomputed {diff.RecomputedValue ?? "unknown"}; reason {diff.Reason ?? "unknown"}");
            }
            else Text("Không có dữ liệu so sánh.");
        }

        Section("IV. Thông tin kiểm toán");
        Text($"Artifact hash (SHA-256): {hash}");
        Text($"ApprovedHash: {approvedHash ?? (view == "AS_APPROVED" ? hash : "unknown")}");
        Text($"AlgorithmVersion: {payload.AlgorithmVersion}; RoundingVersion: {roundingVersion ?? "unknown"}");
        Text($"{(view == "AS_APPROVED" ? "Người duyệt" : "Người tính lại")}: {actor}; thời điểm: {D(eventAt)}");
        if (view == "RECOMPUTED") Text($"Người duyệt: {approvedBy ?? "unknown"}; thời điểm duyệt: {D(approvedAt)}");
        if (reason is not null) Text($"Lý do: {reason}");
        if (validAt is not null || knownAt is not null) Text($"ValidAt: {D(validAt)}; KnownAt: {D(knownAt)}");
        if (referenceStatus is not null) Text($"Reference status: {referenceStatus}");
        gfx?.Dispose();
        for (var i = 0; i < pdf.PageCount; i++)
        {
            using var footer = XGraphics.FromPdfPage(pdf.Pages[i], XGraphicsPdfPageOptions.Append);
            footer.DrawLine(XPens.LightGray, left, 800, right, 800);
            footer.DrawString($"MealTrace  •  Trang {i + 1}/{pdf.PageCount}", body, XBrushes.Black,
                new XRect(left, 807, right - left, 18), XStringFormats.TopRight);
        }
        using var output = new MemoryStream();
        pdf.Save(output, false);
        return output.ToArray();
    }
}

internal static class TextElementEnumeratorExtensions
{
    public static IEnumerable<string> AsEnumerable(this TextElementEnumerator enumerator)
    {
        while (enumerator.MoveNext()) yield return enumerator.GetTextElement();
    }
}
