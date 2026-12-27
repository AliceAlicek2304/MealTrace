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
        IReadOnlyDictionary<Guid, string>? classNames = null, MonthlyReportPayload? approvedPayload = null)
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
            var boxTotal = wrappedLines.Sum(part => part.Height) + 2 * padY;
            if (y + boxTotal > bottom && boxTotal <= bottom - 58) NewPage();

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
            var rowHeight = maxLines * line + 8;
            if (!header && y + rowHeight > bottom && rowHeight + line + 8 <= bottom - 58) NewPage();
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
            "COMPLETE" => "Đầy đủ", "INCOMPLETE" => "Thiếu dữ liệu",
            "UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE" => "Kỳ báo cáo chưa có nhóm tuổi để đối chiếu",
            _ => value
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

        static string Portions(int? value) => value?.ToString() ?? "Chưa có đủ dữ liệu";
        static int? Served(DraftMealLine meal) => meal.MealLevelServedPortionsStatus == "UNAVAILABLE"
            ? null : meal.Serving?.MealServedPortions ?? meal.MealLevelServedPortions;
        string TotalOf(Func<DraftMealLine, int?> read)
        {
            if (payload.Projection.Meals.Count == 0) return "Chưa có đủ dữ liệu";
            long sum = 0;
            foreach (var meal in payload.Projection.Meals)
            {
                if (read(meal) is not int value) return "Chưa có đủ dữ liệu";
                sum += value;
            }
            return sum.ToString(CultureInfo.InvariantCulture);
        }

        // Measure wrapped rows before drawing the section. Oversized groups still paginate normally.
        double RowsHeight(double[] widths, IEnumerable<string[]> rows) =>
            rows.Sum(row => 8 + line * row.Select((cell, index) => Wrap(cell, widths[index] - 12).Count).Max());

        void KeepTogether(double[] widths, IEnumerable<string[]> rows, double extra = 0)
        {
            var height = 36 + RowsHeight(widths, rows);
            if (height + extra <= bottom - 58) height += extra;
            if (y + height > bottom && height <= bottom - 58) NewPage();
        }

        if (y + 36 + 11 * (line + 8) > bottom) NewPage();
        Section("I. Tổng hợp suất ăn và dinh dưỡng");
        var summaryWidths = new[] { 340d, 171d };
        Table(["Chỉ tiêu", "Giá trị"], summaryWidths);
        DrawCells(["Suất đã chốt hiện hành (theo lớp)", payload.Totals.SettledPortions?.ToString() ?? "Chưa có"], summaryWidths, numeric: [false, true]);
        DrawCells(["Suất đã nấu", TotalOf(m => m.Serving?.CookedPortions)], summaryWidths, numeric: [false, true]);
        DrawCells(["Suất đã phục vụ theo bữa", TotalOf(Served)], summaryWidths, numeric: [false, true]);
        DrawCells(["Tổng suất từng món (không dùng để đếm trẻ)", payload.Totals.ServedDishPortions?.ToString() ?? "Chưa có"], summaryWidths, numeric: [false, true]);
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
            var mealMetaLines = Wrap($"Chốt khi phục vụ v{meal.PinnedSettlement?.Version.ToString() ?? "—"}  ·  " +
                $"Bản gần nhất v{meal.LatestSettlement?.Version.ToString() ?? "—"}  ·  " +
                $"Hồ sơ phục vụ v{meal.Serving?.Version.ToString() ?? "—"}", right - left - 16, body);
            mealMetaLines.AddRange(Wrap($"Suất chốt dùng khi phục vụ {Portions(meal.PinnedSettlement?.Count)}  ·  " +
                $"Chốt gần nhất {Portions(meal.LatestSettlement?.Count)}  ·  Nấu {Portions(meal.Serving?.CookedPortions)}  ·  " +
                $"Phục vụ {Portions(Served(meal))}", right - left - 16, body));
            var headingLine = Math.Max(line, Math.Ceiling(heading.Size * 1.4));
            var stripHeight = mealTitleLines.Count * headingLine + mealMetaLines.Count * line + 12;
            var reasonHeight = string.IsNullOrWhiteSpace(meal.Serving?.VarianceReason) ? 0
                : Wrap($"Lý do chênh lệch · {meal.Serving.VarianceReason}", right - left, body).Count * line;
            if (y + stripHeight + reasonHeight + 5 * line > bottom) NewPage();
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
            if (!string.IsNullOrWhiteSpace(meal.Serving?.VarianceReason))
                Text($"Lý do chênh lệch · {meal.Serving?.VarianceReason}");
            var dishes = meal.Serving?.Dishes ?? [];
            if (dishes.Count == 0) Text("Chưa ghi nhận món thực phục vụ.");
            for (var dishIndex = 0; dishIndex < dishes.Count; dishIndex++)
            {
                var dish = dishes[dishIndex];
                var firstSupplier = dish.IngredientUses.FirstOrDefault()?.Allocations.FirstOrDefault()?.Source?.SupplierName;
                var minimumLines = 2 + Wrap(firstSupplier ?? "Chưa rõ", traceWidths[2] - 12).Count;
                if (y + minimumLines * line + 16 > bottom) NewPage();
                Text($"Món {dishIndex + 1}  ·  Nấu {Portions(dish.DishCookedPortions)}  ·  Phục vụ {dish.ServedPortions}", bodyBold);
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
                            ? $"{name} (tên hiện tại)" : "Nguyên liệu chưa xác định";
                    var quantity = $"{N(use.Quantity)} {use.Unit}";
                    var supplier = use.Allocations.FirstOrDefault()?.Source?.SupplierName ?? "Chưa rõ";
                    var firstRow = Math.Max(Wrap(ingredient, traceWidths[0] - 12).Count,
                        Wrap(supplier, traceWidths[2] - 12).Count);
                    if (y + (firstRow + 1) * line + 16 > bottom) NewPage();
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

        static Dictionary<(Guid Ingredient, Guid Version), DraftUseLine> NutrientPins(MonthlyReportPayload? report) =>
            (report?.Projection.Meals ?? []).SelectMany(m => m.Serving?.Dishes ?? [])
                .SelectMany(d => d.IngredientUses).Where(u => u.NutrientVersionId.HasValue)
                .GroupBy(u => (u.IngredientId, u.NutrientVersionId!.Value)).ToDictionary(g => g.Key, g => g.First());

        static string Basis(DraftUseLine use)
        {
            var n = use.Nutrition;
            return $"v{use.NutrientVersion?.Version.ToString() ?? "—"} · {N(n?.KcalPer100G)} kcal · " +
                $"Đạm {N(n?.ProteinPer100G)} g · Béo {N(n?.FatPer100G)} g · Carb {N(n?.CarbPer100G)} g";
        }

        var identifiers = new List<string[]>();
        if (view == "RECOMPUTED")
        {
            const string compareTitle = "III. So sánh tái tính";
            if (comparison is not null)
            {
                var widths = new[] { 160d, 117d, 117d, 117d };
                string[] header = ["Chỉ số", "Đã duyệt", "Tính lại", "Chênh lệch"];
                var rows = comparison.NutrientDeltas.Select(delta => new[] {
                    NutrientName(delta.Nutrient), N(delta.Approved), N(delta.Recomputed), N(delta.Delta)
                }).ToArray();
                KeepTogether(widths, rows.Prepend(header));
                Section(compareTitle);
                Table(header, widths);
                foreach (var row in rows) DrawCells(row, widths, numeric: [false, true, true, true]);
                EndTable();
                if (y + 4 * line > bottom) NewPage();
                Text("Thay đổi đầu vào", heading);
                if (!comparison.InputDifferences.Any()) Text("Không ghi nhận thay đổi đầu vào.");
                var previousPins = NutrientPins(approvedPayload);
                var currentPins = NutrientPins(payload);
                foreach (var diff in comparison.InputDifferences)
                {
                    var label = diff.Kind switch
                    {
                        "MEAL" => "Bữa ăn", "SETTLEMENT" => "Bản chốt hiện hành",
                        "PINNED_SETTLEMENT" => "Bản chốt khi phục vụ", "SERVED_DISH" => "Món phục vụ",
                        "ACTUAL_RECIPE_VERSION" => "Công thức thực tế", "SERVED_PORTIONS" => "Suất món phục vụ",
                        "SUBSTITUTION_REASON" => "Lý do đổi món", "INGREDIENT_USE" => "Nguyên liệu sử dụng",
                        "INGREDIENT_UNIT" => "Đơn vị nguyên liệu", "WEIGHT_BASIS" => "Cơ sở khối lượng",
                        "MISSING_QUANTITY" => "Khối lượng thiếu", "SOURCE_QUANTITY" => "Lượng phân bổ",
                        "SOURCE_UNIT" => "Đơn vị nguồn",
                        "SERVING_VERSION" => "Phiên bản phục vụ", "INPUT_ID" => "Nguyên liệu thực tế",
                        "INGREDIENT_QUANTITY" => "Lượng nguyên liệu", "NUTRIENT_VERSION" => "Phiên bản dinh dưỡng",
                        "SOURCE_VERSION" => "Phiên bản phiếu nguồn", "SUPPLIER_REVISION" => "Phiên bản nhà cung cấp",
                        "SUPPLIER_NAME" => "Tên nhà cung cấp", _ => "Dữ liệu đầu vào"
                    };
                    var before = diff.ApprovedValue ?? "Chưa có";
                    var after = diff.RecomputedValue ?? "Chưa có";
                    var description = $"{label}  ·  Đã duyệt {before}  ·  Tính lại {after}";
                    if (diff.Kind is "MEAL" or "SERVED_DISH" || Guid.TryParse(before, out _) || Guid.TryParse(after, out _))
                    {
                        // Composite values contain a recipe ID and count, or a meal and class ID.
                        identifiers.Add([label, before.Replace(":", " : "), after.Replace(":", " : ")]);
                        var action = diff.ApprovedValue is null ? "Thêm" : diff.RecomputedValue is null ? "Bỏ" : "Thay đổi";
                        description = $"{action} {label.ToLowerInvariant()} (xem mục mã đối chiếu {identifiers.Count}).";
                    }
                    if (diff.Kind == "NUTRIENT_VERSION" && Guid.TryParse(before, out var oldId)
                        && Guid.TryParse(after, out var newId)
                        && previousPins.TryGetValue((diff.InputId, oldId), out var oldUse)
                        && currentPins.TryGetValue((diff.InputId, newId), out var newUse))
                    {
                        var room = diff.ClassId is Guid c && classNames?.TryGetValue(c, out var name) == true
                            ? $" · {name}" : "";
                        description = $"{newUse.IngredientName ?? oldUse.IngredientName ?? "Nguyên liệu"}{room} · " +
                            $"Định mức trên 100 g (mã đối chiếu {identifiers.Count})\n" +
                            $"Đã duyệt {Basis(oldUse)}\nTính lại {Basis(newUse)}";
                    }
                    if (diff.Kind == "WEIGHT_BASIS")
                        description = $"{label}  ·  Đã duyệt {WeightBasisName(before)}  ·  Tính lại {WeightBasisName(after)}";
                    if (!string.IsNullOrWhiteSpace(diff.Reason)) description += $"  ·  Lý do {diff.Reason}";
                    var lines = Wrap(description, right - left, body).Count;
                    if (y + lines * line > bottom && lines * line <= bottom - 58) NewPage();
                    Text(description);
                }
            }
            else
            {
                Section(compareTitle);
                Text("Không có dữ liệu so sánh.");
            }
        }

        var auditWidths = new[] { 150d, 361d };
        string[] auditHeader = ["Chỉ mục", "Giá trị"];
        var audit = new List<string[]> { new[] { "Mã kiểm tra SHA-256", hash } };
        if (view == "RECOMPUTED")
            audit.Add(["Mã kiểm tra bản duyệt gốc", approvedHash ?? "Chưa có"]);
        audit.Add(["Thuật toán / Làm tròn", $"{payload.AlgorithmVersion}  ·  {roundingVersion ?? "Chưa có"}"]);
        audit.Add([view == "AS_APPROVED" ? "Người duyệt / Thời gian" : "Người tính lại / Thời gian", $"{actor}  ·  {D(eventAt)}"]);
        if (view == "RECOMPUTED")
            audit.Add(["Người duyệt gốc", $"{approvedBy ?? "Chưa có"}  ·  {D(approvedAt)}"]);
        if (reason is not null) audit.Add(["Lý do", reason]);
        if (validAt is not null || knownAt is not null)
            audit.Add(["Hiệu lực / Ghi nhận", $"Hiệu lực tại: {D(validAt)}  ·  dữ liệu ghi nhận đến: {D(knownAt)}"]);
        if (referenceStatus is not null)
            audit.Add(["Trạng thái tham chiếu", StatusName(referenceStatus)]);
        double[] idWidths = [111, 200, 200];
        string[] idHeader = ["Mã đối chiếu", "Đã duyệt", "Tính lại"];
        for (var i = 0; i < identifiers.Count; i++)
            identifiers[i][0] = $"{i + 1}. {identifiers[i][0]}";
        var idHeight = identifiers.Count == 0 ? 0 : 4 + RowsHeight(idWidths, identifiers.Prepend(idHeader));
        KeepTogether(auditWidths, audit.Prepend(auditHeader), idHeight);
        Section(view == "RECOMPUTED" ? "IV. Thông tin kiểm toán" : "III. Thông tin kiểm toán");
        Table(auditHeader, auditWidths);
        foreach (var row in audit) DrawCells(row, auditWidths);
        EndTable();
        if (identifiers.Count > 0)
        {
            KeepTogether(idWidths, identifiers.Prepend(idHeader));
            Table(idHeader, idWidths);
            foreach (var row in identifiers) DrawCells(row, idWidths);
            EndTable();
        }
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
