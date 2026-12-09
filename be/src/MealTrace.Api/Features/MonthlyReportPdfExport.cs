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
        MonthlyReportComparison? comparison = null, string? roundingVersion = null,
        IReadOnlyDictionary<Guid, string>? ingredientNames = null,
        IReadOnlyDictionary<Guid, string>? classNames = null)
    {
        EnsureFontResolver();
        using var pdf = new PdfDocument();
        var body = new XFont("MealTrace Noto", 9, XFontStyleEx.Regular);
        var bodyBold = new XFont("MealTrace Noto", 9, XFontStyleEx.Bold);
        var title = new XFont("MealTrace Noto", 17, XFontStyleEx.Bold);
        var heading = new XFont("MealTrace Noto", 11, XFontStyleEx.Bold);
        XGraphics? gfx = null;
        const double left = 42, right = 553, bottom = 784, line = 13;
        var accent = XColor.FromArgb(31, 91, 75);
        var accentBrush = new XSolidBrush(accent);
        var paleBrush = new XSolidBrush(XColor.FromArgb(239, 247, 243));
        var stripeBrush = new XSolidBrush(XColor.FromArgb(248, 250, 249));
        double y = 0;
        int pageNumber = 0;
        int tableRow = 0;
        string? activeHeader = null;
        double[]? activeWidths = null;

        void NewPage()
        {
            gfx?.Dispose();
            var page = pdf.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            gfx = XGraphics.FromPdfPage(page);
            pageNumber++;
            y = 58;
            gfx.DrawRectangle(accentBrush, 0, 0, page.Width.Point, 44);
            gfx.DrawString("MealTrace  |  BÁO CÁO BỮA ĂN BÁN TRÚ", bodyBold, XBrushes.White,
                new XRect(left, 14, right - left, 18), XStringFormats.TopLeft);
            if (activeHeader is not null && activeWidths is not null)
                DrawCells(activeHeader.Split('|'), activeWidths, true);
        }
        void Space(double height = 7)
        {
            if (y + height > bottom) NewPage();
            y += height;
        }
        List<string> Wrap(string? value, double width, XFont? face = null)
        {
            face ??= body;
            var result = new List<string>();
            var normalized = (value ?? "Chưa có").Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n').Replace("\t", "    ", StringComparison.Ordinal);
            foreach (var paragraph in normalized.Split('\n'))
            {
                var current = new StringBuilder();
                foreach (var element in StringInfo.GetTextElementEnumerator(paragraph).AsEnumerable())
                {
                    if (current.Length > 0 && gfx!.MeasureString(current.ToString() + element, face).Width > width)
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
            var textLine = Math.Max(line, Math.Ceiling(face.Size * 1.4));
            foreach (var part in Wrap(value, right - left, face))
            {
                if (y + textLine > bottom) NewPage();
                gfx!.DrawString(part, face, XBrushes.Black,
                    new XRect(left, y, right - left, textLine), XStringFormats.TopLeft);
                y += textLine;
            }
        }
        void Section(string value)
        {
            activeHeader = null;
            activeWidths = null;
            if (y + 32 > bottom) NewPage();
            y += 8;
            gfx!.DrawRectangle(paleBrush, left, y, right - left, 23);
            gfx.DrawRectangle(accentBrush, left, y, 4, 23);
            gfx.DrawString(value, heading, accentBrush,
                new XRect(left + 11, y + 4, right - left - 18, 16), XStringFormats.TopLeft);
            y += 28;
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
                    gfx!.DrawRectangle(accentBrush, left, y, right - left, height);
                else if (tableRow % 2 == 1)
                    gfx!.DrawRectangle(stripeBrush, left, y, right - left, height);
                double x = left;
                for (var c = 0; c < widths.Length; c++)
                {
                    var cell = string.Join("\n", columns[c].Skip(offset).Take(count));
                    var lines = cell.Split('\n');
                    for (var j = 0; j < lines.Length; j++)
                        gfx!.DrawString(lines[j], header ? bodyBold : body,
                            header ? XBrushes.White : XBrushes.Black,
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
            if (!header) tableRow++;
        }
        void Table(string[] headers, double[] widths)
        {
            activeHeader = string.Join("|", headers);
            activeWidths = widths;
            tableRow = 0;
            if (y + 25 > bottom) NewPage();
            else DrawCells(headers, widths, true);
        }
        void EndTable() { activeHeader = null; activeWidths = null; Space(4); }
        static string N(decimal? value) => value?.ToString("0.##", CultureInfo.GetCultureInfo("vi-VN")) ?? "Chưa có";
        static string D(DateTimeOffset? value) => value?.ToOffset(TimeSpan.FromHours(7))
            .ToString("dd/MM/yyyy HH:mm 'UTC+7'", CultureInfo.GetCultureInfo("vi-VN")) ?? "Chưa có";
        static string MealName(string value) => value switch
        {
            "Breakfast" => "Bữa sáng", "Lunch" => "Bữa trưa", "Snack" or "AfternoonSnack" => "Bữa phụ",
            _ => value
        };
        static string ViewName(string value) => value switch
        {
            "AS_APPROVED" => "Bản đã duyệt", "RECOMPUTED" => "Bản tính lại", _ => value
        };
        static string StatusName(string value) => value switch
        {
            "COMPLETE" => "Đầy đủ", "INCOMPLETE" => "Thiếu dữ liệu", _ => value
        };
        static string WeightBasisName(string value) => value switch
        {
            "gross" => "khối lượng thô", "edible" => "khối lượng ăn được", _ => value
        };
        static string NutrientName(string value) => value switch
        {
            "kcal" => "Năng lượng (kcal)", "proteinG" => "Đạm (g)",
            "fatG" => "Chất béo (g)", "carbG" => "Carbohydrate (g)", _ => value
        };

        NewPage();
        var scope = payload.Projection.Scope;
        Text("BÁO CÁO BỮA ĂN BÁN TRÚ", title);
        Space(5);
        Text($"{ViewName(view)}  ·  Kỳ báo cáo: {scope.PeriodStart:dd/MM/yyyy} – {scope.PeriodEnd:dd/MM/yyyy}", bodyBold);
        var selectedClasses = scope.ClassIds.Select(classId =>
            classNames is not null && classNames.TryGetValue(classId, out var name) ? name : "Lớp").Distinct();
        Text($"Lớp: {string.Join(", ", selectedClasses)}");
        Text($"Bữa ăn: {string.Join(", ", scope.MealTypes.Select(MealName))}");

        Section("I. Tổng hợp suất ăn và dinh dưỡng");
        var summaryWidths = new[] { 340d, 171d };
        Table(["Chỉ tiêu", "Giá trị"], summaryWidths);
        DrawCells(["Số suất đã chốt (theo lớp)", payload.Totals.SettledPortions?.ToString() ?? "Chưa có"], summaryWidths, numeric: [false, true]);
        DrawCells(["Số suất thực tế (tổng theo món, không phải số trẻ)", payload.Totals.ServedDishPortions?.ToString() ?? "Chưa có"], summaryWidths, numeric: [false, true]);
        DrawCells(["Năng lượng (kcal)", N(payload.Totals.Kcal.RoundedTotalIfKnown)], summaryWidths, numeric: [false, true]);
        DrawCells(["Đạm (g)", N(payload.Totals.ProteinG.RoundedTotalIfKnown)], summaryWidths, numeric: [false, true]);
        DrawCells(["Chất béo (g)", N(payload.Totals.FatG.RoundedTotalIfKnown)], summaryWidths, numeric: [false, true]);
        DrawCells(["Carbohydrate (g)", N(payload.Totals.CarbG.RoundedTotalIfKnown)], summaryWidths, numeric: [false, true]);
        DrawCells(["Trạng thái dữ liệu", StatusName(payload.CompletenessStatus)], summaryWidths);
        EndTable();

        Section("II. Chi tiết truy xuất nguồn gốc");
        var traceWidths = new[] { 150d, 76d, 133d, 152d };
        foreach (var meal in payload.Projection.Meals)
        {
            var className = classNames is not null && classNames.TryGetValue(meal.ClassId, out var foundClass)
                ? foundClass : "Lớp";
            Text($"{meal.Date:dd/MM/yyyy}  ·  {className}  ·  {MealName(meal.MealType)}", heading);
            Text($"Bản suất đã chốt v{meal.PinnedSettlement?.Version.ToString() ?? "—"}  ·  " +
                $"Bản gần nhất v{meal.LatestSettlement?.Version.ToString() ?? "—"}  ·  " +
                $"Hồ sơ phục vụ v{meal.Serving?.Version.ToString() ?? "—"}");
            var dishes = meal.Serving?.Dishes ?? [];
            if (dishes.Count == 0) Text("Chưa ghi nhận món thực phục vụ.");
            for (var dishIndex = 0; dishIndex < dishes.Count; dishIndex++)
            {
                var dish = dishes[dishIndex];
                Text($"Món {dishIndex + 1}  ·  {dish.ServedPortions} suất", bodyBold);
                Table(["Nguyên liệu", "Số lượng", "Nhà cung cấp", "Chứng từ / lô"], traceWidths);
                if (dish.IngredientUses.Count == 0)
                    DrawCells(["Chưa ghi nhận nguyên liệu", "—", "—", "—"], traceWidths);
                foreach (var use in dish.IngredientUses)
                {
                    var ingredient = !string.IsNullOrWhiteSpace(use.IngredientName)
                        ? use.IngredientName!
                        : ingredientNames is not null && ingredientNames.TryGetValue(use.IngredientId, out var name)
                            ? name : "Nguyên liệu chưa xác định";
                    var quantity = $"{N(use.Quantity)} {use.Unit}";
                    if (use.Allocations.Count == 0)
                        DrawCells([ingredient, quantity, "Chưa rõ", "Chưa có chứng từ"], traceWidths);
                    foreach (var allocation in use.Allocations)
                        DrawCells([ingredient, $"{N(allocation.Quantity)} {allocation.Unit}",
                            allocation.Source?.SupplierName ?? "Chưa rõ",
                            $"Ngày {allocation.Source?.ReferenceDate.ToString("dd/MM/yyyy") ?? "Chưa rõ"}; lô {allocation.Source?.LotRef ?? "Chưa ghi"}; " +
                            $"chứng từ {allocation.Source?.DeliveryRef ?? "Chưa ghi"}"], traceWidths);
                    Text($"Dinh dưỡng v{use.NutrientVersion?.Version.ToString() ?? "—"}  ·  " +
                        $"cơ sở khối lượng: {WeightBasisName(use.WeightBasis)}  ·  " +
                        (use.MissingQuantity is > 0
                            ? $"thiếu {N(use.MissingQuantity)} {use.Unit}"
                            : "không thiếu khối lượng") +
                        (string.IsNullOrWhiteSpace(use.MissingReason) ? "" : $" ({use.MissingReason})"));
                    foreach (var allocation in use.Allocations)
                    {
                        var source = allocation.Source;
                        if (source is not null)
                            Text($"Nguồn {N(source.SourceQuantity)} {source.SourceUnit}  ·  " +
                                $"nhà cung cấp {source.SupplierName}  ·  phiên bản nguồn v{source.Version}  ·  " +
                                $"ghi nhận {D(source.SourceRecordedAt)}");
                    }
                    if (use.Nutrition is { } nutrition)
                    {
                        Text($"Dinh dưỡng mỗi 100 g: {N(nutrition.KcalPer100G)} kcal  ·  " +
                            $"đạm {N(nutrition.ProteinPer100G)} g  ·  béo {N(nutrition.FatPer100G)} g  ·  " +
                            $"carbohydrate {N(nutrition.CarbPer100G)} g");
                        Text($"Đóng góp cho món: {N(nutrition.Kcal)} kcal  ·  đạm {N(nutrition.ProteinG)} g  ·  " +
                            $"béo {N(nutrition.FatG)} g  ·  carbohydrate {N(nutrition.CarbG)} g");
                    }
                }
                EndTable();
            }
            Space(5);
        }
        if (payload.Projection.Meals.Count == 0) Text("Không có bữa ăn trong dữ liệu báo cáo.");

        if (view == "RECOMPUTED")
        {
            Section("III. So sánh tái tính");
            if (comparison is not null)
            {
                var compareWidths = new[] { 160d, 117d, 117d, 117d };
                Table(["Chỉ số", "Đã duyệt", "Tính lại", "Chênh lệch"], compareWidths);
                foreach (var delta in comparison.NutrientDeltas)
                    DrawCells([NutrientName(delta.Nutrient), N(delta.Approved), N(delta.Recomputed), N(delta.Delta)],
                        compareWidths, numeric: [false, true, true, true]);
                EndTable();
                Text("Thay đổi đầu vào", heading);
                foreach (var diff in comparison.InputDifferences)
                    Text($"{diff.Kind}; giá trị đã duyệt: {diff.ApprovedValue ?? "Chưa có"} → " +
                        $"tính lại: {diff.RecomputedValue ?? "Chưa có"}; lý do: {diff.Reason ?? "Chưa có"}");
            }
            else Text("Không có dữ liệu so sánh.");
        }

        Section(view == "RECOMPUTED" ? "IV. Thông tin kiểm toán" : "III. Thông tin kiểm toán");
        Text($"Mã kiểm tra SHA-256: {hash}");
        Text($"Phiên bản thuật toán: {payload.AlgorithmVersion}  ·  quy tắc làm tròn: {roundingVersion ?? "Chưa có"}");
        Text($"{(view == "AS_APPROVED" ? "Người duyệt" : "Người tính lại")}: {actor}  ·  {D(eventAt)}");
        if (view == "RECOMPUTED") Text($"Người duyệt: {approvedBy ?? "Chưa có"}  ·  {D(approvedAt)}");
        if (reason is not null) Text($"Lý do: {reason}");
        if (validAt is not null || knownAt is not null) Text($"Hiệu lực tại: {D(validAt)}  ·  dữ liệu ghi nhận đến: {D(knownAt)}");
        if (referenceStatus is not null) Text($"Trạng thái dữ liệu tham chiếu: {StatusName(referenceStatus)}");
        gfx?.Dispose();
        for (var i = 0; i < pdf.PageCount; i++)
        {
            using var footer = XGraphics.FromPdfPage(pdf.Pages[i], XGraphicsPdfPageOptions.Append);
            footer.DrawLine(new XPen(XColor.FromArgb(214, 226, 220)), left, 800, right, 800);
            footer.DrawString($"MealTrace  ·  Trang {i + 1}/{pdf.PageCount}", body, accentBrush,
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
