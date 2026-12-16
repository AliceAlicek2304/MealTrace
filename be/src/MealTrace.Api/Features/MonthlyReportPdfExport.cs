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
        private static readonly byte[] RegularFont = LoadRegularFont();
        private static readonly byte[] BoldFont = LoadBoldFont(RegularFont);

        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
            familyName == "MealTrace Noto"
                ? new FontResolverInfo(isBold ? "mealtrace-bold" : "mealtrace-regular")
                : null;

        public byte[]? GetFont(string faceName) => faceName switch
        {
            "mealtrace-bold" => BoldFont,
            "mealtrace-regular" => RegularFont,
            _ => null
        };

        private static byte[] LoadRegularFont()
        {
            string[] candidates =
            [
                @"C:\Windows\Fonts\segoeui.ttf",
                "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf"
            ];
            foreach (var path in candidates)
            {
                if (File.Exists(path)) return File.ReadAllBytes(path);
            }
            using var input = typeof(NotoFontResolver).Assembly.GetManifestResourceStream(
                "MealTrace.Api.Fonts.NotoSans-Regular.ttf")
                ?? throw new InvalidOperationException("Embedded Vietnamese PDF font is missing.");
            using var output = new MemoryStream();
            input.CopyTo(output);
            return output.ToArray();
        }

        private static byte[] LoadBoldFont(byte[] regularFallback)
        {
            string[] candidates =
            [
                @"C:\Windows\Fonts\segoeuib.ttf",
                "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
                "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf"
            ];
            foreach (var path in candidates)
            {
                if (File.Exists(path)) return File.ReadAllBytes(path);
            }
            return regularFallback;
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
        var bodySmall = new XFont("MealTrace Noto", 8.5, XFontStyleEx.Regular);
        var bodySmallBold = new XFont("MealTrace Noto", 8.5, XFontStyleEx.Bold);
        var title = new XFont("MealTrace Noto", 17, XFontStyleEx.Bold);
        var heading = new XFont("MealTrace Noto", 11, XFontStyleEx.Bold);
        XGraphics? gfx = null;
        const double left = 42, right = 553, bottom = 784, line = 13;
        var accent = XColor.FromArgb(31, 91, 75);
        var accentBrush = new XSolidBrush(accent);
        var paleBrush = new XSolidBrush(XColor.FromArgb(239, 247, 243));
        var stripeBrush = new XSolidBrush(XColor.FromArgb(248, 250, 249));
        var boxFillBrush = new XSolidBrush(XColor.FromArgb(248, 250, 252));
        var subHeaderBrush = new XSolidBrush(XColor.FromArgb(241, 245, 249));
        var borderPen = new XPen(XColor.FromArgb(203, 213, 225), 0.75);
        double y = 0;
        int pageNumber = 0;
        int tableRow = 0;
        bool isTableTop = true;
        string? activeHeader = null;
        double[]? activeWidths = null;

        static string NormalizeText(string? value) =>
            (value ?? "Chưa có").Normalize(NormalizationForm.FormC);
        void NewPage()
        {
            gfx?.Dispose();
            var page = pdf.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            gfx = XGraphics.FromPdfPage(page);
            pageNumber++;
            y = 58;
            gfx.DrawRectangle(accentBrush, 0, 0, page.Width.Point, 44);
            gfx.DrawString(NormalizeText("MealTrace  |  BÁO CÁO BỮA ĂN BÁN TRÚ"), bodyBold, XBrushes.White,
                new XRect(left, 14, right - left, 18), XStringFormats.TopLeft);
            if (activeHeader is not null && activeWidths is not null)
            {
                isTableTop = true;
                DrawCells(activeHeader.Split('|'), activeWidths, true);
            }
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
            var normalized = NormalizeText(value)
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n')
                .Replace("\t", "    ", StringComparison.Ordinal);
            foreach (var paragraph in normalized.Split('\n'))
            {
                if (paragraph.Length == 0)
                {
                    result.Add(string.Empty);
                    continue;
                }
                var current = new StringBuilder();
                foreach (var word in paragraph.Split(' '))
                {
                    if (current.Length > 0)
                    {
                        var candidate = current.ToString() + " " + word;
                        if (gfx!.MeasureString(candidate, face).Width <= width)
                        {
                            current.Append(' ').Append(word);
                            continue;
                        }
                        result.Add(current.ToString());
                        current.Clear();
                    }
                    if (gfx!.MeasureString(word, face).Width <= width)
                    {
                        current.Append(word);
                        continue;
                    }
                    foreach (var element in StringInfo.GetTextElementEnumerator(word).AsEnumerable())
                    {
                        if (current.Length > 0 && gfx!.MeasureString(current.ToString() + element, face).Width > width)
                        {
                            result.Add(current.ToString());
                            current.Clear();
                        }
                        current.Append(element);
                    }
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
            gfx.DrawString(NormalizeText(value), heading, accentBrush,
                new XRect(left + 11, y + 3, right - left - 18, 18), XStringFormats.TopLeft);
            y += 28;
        }
        void DrawBoxedLines(IReadOnlyList<(string Label, string Value)> items, XFont regularFont, XFont boldFont, bool leftAccent = false)
        {
            const double padX = 8, padY = 8;
            var innerLeft = left + padX + (leftAccent ? 4 : 0);
            var innerWidth = right - innerLeft - padX;
            var itemLine = Math.Max(12.5, Math.Ceiling(regularFont.Size * 1.4));
            var wrappedLines = new List<(string? Label, string Text, double Height)>();
            foreach (var (label, value) in items)
            {
                var normLabel = NormalizeText(label);
                var normValue = NormalizeText(value);
                var combined = string.IsNullOrEmpty(normLabel) ? normValue : $"{normLabel} {normValue}";
                var parts = Wrap(combined, innerWidth, regularFont);
                for (var idx = 0; idx < parts.Count; idx++)
                {
                    if (idx == 0 && !string.IsNullOrEmpty(normLabel) && parts[0].StartsWith(normLabel, StringComparison.Ordinal))
                    {
                        var rest = parts[0][normLabel.Length..];
                        wrappedLines.Add((normLabel, rest, itemLine));
                    }
                    else
                    {
                        wrappedLines.Add((null, parts[idx], itemLine));
                    }
                }
            }
            if (wrappedLines.Count == 0) return;

            var offset = 0;
            while (offset < wrappedLines.Count)
            {
                if (y + wrappedLines[offset].Height + padY * 2 > bottom)
                {
                    NewPage();
                    continue;
                }
                var count = 0;
                double contentHeight = 0;
                while (offset + count < wrappedLines.Count &&
                    y + contentHeight + wrappedLines[offset + count].Height + padY * 2 <= bottom)
                {
                    contentHeight += wrappedLines[offset + count].Height;
                    count++;
                }
                var boxHeight = contentHeight + padY * 2;
                gfx!.DrawRectangle(boxFillBrush, left, y, right - left, boxHeight);
                gfx.DrawRectangle(borderPen, left, y, right - left, boxHeight);
                if (leftAccent)
                    gfx.DrawRectangle(accentBrush, left, y, 4, boxHeight);
                var ty = y + padY;
                for (var i = 0; i < count; i++)
                {
                    var (lineLabel, textLine, height) = wrappedLines[offset + i];
                    var drawX = innerLeft;
                    if (!string.IsNullOrEmpty(lineLabel))
                    {
                        gfx.DrawString(lineLabel, boldFont, XBrushes.Black,
                            new XRect(drawX, ty, innerWidth, height), XStringFormats.TopLeft);
                        drawX += gfx.MeasureString(lineLabel, boldFont).Width;
                    }
                    if (!string.IsNullOrEmpty(textLine))
                    {
                        gfx.DrawString(textLine, regularFont, XBrushes.Black,
                            new XRect(drawX, ty, right - padX - drawX, height), XStringFormats.TopLeft);
                    }
                    ty += height;
                }
                y += boxHeight;
                offset += count;
                if (offset < wrappedLines.Count) NewPage();
            }
        }
        void DrawSummaryGrid((string Label, string Value)[,] grid)
        {
            const double padX = 8, padY = 8;
            double[] colWidths = [255d, 256d];
            var rowCount = grid.GetLength(0);
            var wrappedRows = new List<(string Label, string Text)[][]>();
            var rowHeights = new double[rowCount];
            for (var r = 0; r < rowCount; r++)
            {
                var cols = new (string Label, string Text)[2][];
                var maxLines = 1;
                for (var c = 0; c < 2; c++)
                {
                    var (lbl, val) = grid[r, c];
                    var normLbl = NormalizeText(lbl);
                    var normVal = NormalizeText(val);
                    var parts = Wrap($"{normLbl} {normVal}", colWidths[c] - padX * 2, body);
                    var cellLines = new (string Label, string Text)[parts.Count];
                    for (var idx = 0; idx < parts.Count; idx++)
                    {
                        if (idx == 0 && parts[0].StartsWith(normLbl, StringComparison.Ordinal))
                            cellLines[idx] = (normLbl, parts[0][normLbl.Length..]);
                        else
                            cellLines[idx] = (string.Empty, parts[idx]);
                    }
                    cols[c] = cellLines;
                    maxLines = Math.Max(maxLines, cellLines.Length);
                }
                wrappedRows.Add(cols);
                rowHeights[r] = maxLines * line + padY * 2;
            }

            var totalHeight = rowHeights.Sum();
            if (y + totalHeight > bottom) NewPage();
            var startY = y;
            gfx!.DrawRectangle(boxFillBrush, left, startY, right - left, totalHeight);
            for (var r = 0; r < rowCount; r++)
            {
                var rowH = rowHeights[r];
                var colX = left;
                for (var c = 0; c < 2; c++)
                {
                    var cellLines = wrappedRows[r][c];
                    for (var j = 0; j < cellLines.Length; j++)
                    {
                        var (lbl, txt) = cellLines[j];
                        var drawX = colX + padX;
                        var drawY = y + padY + j * line;
                        if (!string.IsNullOrEmpty(lbl))
                        {
                            gfx.DrawString(lbl, bodyBold, XBrushes.Black,
                                new XRect(drawX, drawY, colWidths[c] - padX * 2, line), XStringFormats.TopLeft);
                            drawX += gfx.MeasureString(lbl, bodyBold).Width;
                        }
                        if (!string.IsNullOrEmpty(txt))
                        {
                            gfx.DrawString(txt, body, XBrushes.Black,
                                new XRect(drawX, drawY, colX + colWidths[c] - padX - drawX, line), XStringFormats.TopLeft);
                        }
                    }
                    colX += colWidths[c];
                }
                y += rowH;
                if (r < rowCount - 1)
                    gfx.DrawLine(borderPen, left, y, right, y);
            }
            gfx.DrawLine(borderPen, left + colWidths[0], startY, left + colWidths[0], y);
            gfx.DrawRectangle(borderPen, left, startY, right - left, totalHeight);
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
                if (header || isTableTop)
                {
                    gfx!.DrawLine(borderPen, left, y, right, y);
                    isTableTop = false;
                }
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
                    if (c < widths.Length - 1) gfx!.DrawLine(borderPen, x, y, x, y + height);
                }
                gfx!.DrawLine(borderPen, left, y, left, y + height);
                gfx!.DrawLine(borderPen, right, y, right, y + height);
                gfx!.DrawLine(borderPen, left, y + height, right, y + height);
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
            isTableTop = true;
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
        var selectedClasses = scope.ClassIds.Select(classId =>
            classNames is not null && classNames.TryGetValue(classId, out var name) && !string.IsNullOrWhiteSpace(name)
                ? name : "Lớp").Distinct();
        DrawSummaryGrid(new (string Label, string Value)[,]
        {
            { ("Trạng thái:", ViewName(view)), ("Kỳ báo cáo:", $"{scope.PeriodStart:dd/MM/yyyy} – {scope.PeriodEnd:dd/MM/yyyy}") },
            { ("Lớp:", string.Join(", ", selectedClasses)), ("Bữa ăn:", string.Join(", ", scope.MealTypes.Select(MealName))) }
        });
        Space(4);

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
            var className = classNames is not null && classNames.TryGetValue(meal.ClassId, out var foundClass) && !string.IsNullOrWhiteSpace(foundClass)
                ? foundClass : "Lớp";
            var mealTitleLines = Wrap($"{meal.Date:dd/MM/yyyy}  ·  {className}  ·  {MealName(meal.MealType)}", right - left - 16, heading);
            var mealMetaLines = Wrap($"Bản suất đã chốt v{meal.PinnedSettlement?.Version.ToString() ?? "—"}  ·  " +
                $"Bản gần nhất v{meal.LatestSettlement?.Version.ToString() ?? "—"}  ·  " +
                $"Hồ sơ phục vụ v{meal.Serving?.Version.ToString() ?? "—"}", right - left - 16, body);
            var headingLine = Math.Max(line, Math.Ceiling(heading.Size * 1.4));
            var stripHeight = mealTitleLines.Count * headingLine + mealMetaLines.Count * line + 12;
            if (y + stripHeight > bottom) NewPage();
            gfx!.DrawRectangle(subHeaderBrush, left, y, right - left, stripHeight);
            gfx.DrawRectangle(borderPen, left, y, right - left, stripHeight);
            var sy = y + 6;
            foreach (var part in mealTitleLines)
            {
                gfx.DrawString(part, heading, accentBrush, new XRect(left + 8, sy, right - left - 16, headingLine), XStringFormats.TopLeft);
                sy += headingLine;
            }
            foreach (var part in mealMetaLines)
            {
                gfx.DrawString(part, body, XBrushes.Black, new XRect(left + 8, sy, right - left - 16, line), XStringFormats.TopLeft);
                sy += line;
            }
            y += stripHeight;
            Space(4);
            var dishes = meal.Serving?.Dishes ?? [];
            if (dishes.Count == 0) Text("Chưa ghi nhận món thực phục vụ.");
            for (var dishIndex = 0; dishIndex < dishes.Count; dishIndex++)
            {
                var dish = dishes[dishIndex];
                Text($"Món {dishIndex + 1}  ·  {dish.ServedPortions} suất", bodyBold);
                if (dish.IngredientUses.Count == 0)
                {
                    Table(["Nguyên liệu", "Số lượng", "Nhà cung cấp", "Chứng từ / lô"], traceWidths);
                    DrawCells(["Chưa ghi nhận nguyên liệu", "—", "—", "—"], traceWidths);
                    EndTable();
                }
                foreach (var use in dish.IngredientUses)
                {
                    var ingredient = !string.IsNullOrWhiteSpace(use.IngredientName)
                        ? use.IngredientName!
                        : ingredientNames is not null && ingredientNames.TryGetValue(use.IngredientId, out var name)
                            ? name : "Nguyên liệu chưa xác định";
                    var quantity = $"{N(use.Quantity)} {use.Unit}";
                    Table(["Nguyên liệu", "Số lượng", "Nhà cung cấp", "Chứng từ / lô"], traceWidths);
                    if (use.Allocations.Count == 0)
                        DrawCells([ingredient, quantity, "Chưa rõ", "Chưa có chứng từ"], traceWidths);
                    foreach (var allocation in use.Allocations)
                        DrawCells([ingredient, $"{N(allocation.Quantity)} {allocation.Unit}",
                            allocation.Source?.SupplierName ?? "Chưa rõ",
                            $"Ngày {allocation.Source?.ReferenceDate.ToString("dd/MM/yyyy") ?? "Chưa rõ"}; lô {allocation.Source?.LotRef ?? "Chưa ghi"}; " +
                            $"chứng từ {allocation.Source?.DeliveryRef ?? "Chưa ghi"}"], traceWidths);
                    EndTable();
                    var missingText = use.MissingQuantity is > 0
                        ? $"Thiếu {N(use.MissingQuantity)} {use.Unit}"
                        : "Không thiếu khối lượng";
                    if (!string.IsNullOrWhiteSpace(use.MissingReason))
                        missingText += $" ({use.MissingReason})";
                    var detailLines = new List<(string Label, string Value)>
                    {
                        ("Định mức:", $"Dinh dưỡng v{use.NutrientVersion?.Version.ToString() ?? "—"}  ·  Cơ sở: {WeightBasisName(use.WeightBasis)}  ·  {missingText}")
                    };
                    foreach (var allocation in use.Allocations)
                    {
                        var source = allocation.Source;
                        if (source is not null)
                            detailLines.Add(("Phiếu nguồn:", $"{N(source.SourceQuantity)} {source.SourceUnit}  ·  " +
                                $"NCC: {source.SupplierName}  ·  Phiên bản v{source.Version}  ·  " +
                                $"Ghi nhận: {D(source.SourceRecordedAt)}"));
                    }
                    if (use.Nutrition is { } nutrition)
                    {
                        detailLines.Add(("Dinh dưỡng / 100 g:", $"{N(nutrition.KcalPer100G)} kcal  ·  " +
                            $"Đạm {N(nutrition.ProteinPer100G)} g  ·  Béo {N(nutrition.FatPer100G)} g  ·  " +
                            $"Carb {N(nutrition.CarbPer100G)} g"));
                        detailLines.Add(("Đóng góp cho món:", $"{N(nutrition.Kcal)} kcal  ·  Đạm {N(nutrition.ProteinG)} g  ·  " +
                            $"Béo {N(nutrition.FatG)} g  ·  Carb {N(nutrition.CarbG)} g"));
                    }
                    DrawBoxedLines(detailLines, bodySmall, bodySmallBold, leftAccent: true);
                    Space(4);
                }
                Space(4);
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
        var auditWidths = new[] { 150d, 361d };
        Table(["Chỉ mục", "Giá trị"], auditWidths);
        DrawCells(["Mã kiểm tra SHA-256", hash], auditWidths);
        if (view == "RECOMPUTED")
            DrawCells(["Mã kiểm tra bản duyệt gốc", approvedHash ?? "Chưa có"], auditWidths);
        DrawCells(["Thuật toán / Làm tròn", $"{payload.AlgorithmVersion}  ·  {roundingVersion ?? "Chưa có"}"], auditWidths);
        DrawCells([view == "AS_APPROVED" ? "Người duyệt / Thời gian" : "Người tính lại / Thời gian", $"{actor}  ·  {D(eventAt)}"], auditWidths);
        if (view == "RECOMPUTED")
            DrawCells(["Người duyệt gốc", $"{approvedBy ?? "Chưa có"}  ·  {D(approvedAt)}"], auditWidths);
        if (reason is not null)
            DrawCells(["Lý do", reason], auditWidths);
        if (validAt is not null || knownAt is not null)
            DrawCells(["Hiệu lực / Ghi nhận", $"Hiệu lực tại: {D(validAt)}  ·  dữ liệu ghi nhận đến: {D(knownAt)}"], auditWidths);
        if (referenceStatus is not null)
            DrawCells(["Trạng thái tham chiếu", StatusName(referenceStatus)], auditWidths);
        EndTable();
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
