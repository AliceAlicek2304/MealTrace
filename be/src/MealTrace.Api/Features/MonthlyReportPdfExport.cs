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
        var font = new XFont("MealTrace Noto", 9, XFontStyleEx.Regular);
        PdfPage? page = null;
        XGraphics? gfx = null;
        double y = 0;
        void NewPage()
        {
            gfx?.Dispose();
            page = pdf.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            gfx = XGraphics.FromPdfPage(page);
            y = 38;
        }
        void Line(string value)
        {
            if (gfx is null) NewPage();
            const double width = 510;
            var normalized = (value ?? string.Empty)
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n')
                .Replace("\t", "    ", StringComparison.Ordinal);
            foreach (var paragraph in normalized.Split('\n'))
            {
                if (paragraph.Length == 0)
                {
                    Draw(string.Empty);
                    continue;
                }
                var words = paragraph.Split(' ');
                var current = string.Empty;
                foreach (var word in words)
                {
                    if (gfx!.MeasureString(word, font).Width > width)
                    {
                        if (current.Length > 0)
                        {
                            Draw(current);
                            current = string.Empty;
                        }
                        var chunk = new StringBuilder();
                        var enumerator = StringInfo.GetTextElementEnumerator(word);
                        while (enumerator.MoveNext())
                        {
                            var element = enumerator.GetTextElement();
                            var nextChunk = chunk.Length == 0 ? element : chunk + element;
                            if (chunk.Length > 0 && gfx.MeasureString(nextChunk, font).Width > width)
                            {
                                Draw(chunk.ToString());
                                chunk.Clear();
                            }
                            chunk.Append(element);
                        }
                        current = chunk.ToString();
                        continue;
                    }
                    var candidate = current.Length == 0 ? word : current + " " + word;
                    if (gfx.MeasureString(candidate, font).Width > width && current.Length > 0)
                    {
                        Draw(current);
                        current = word;
                    }
                    else current = candidate;
                }
                if (current.Length > 0) Draw(current);
            }
        }
        void Draw(string value)
        {
            if (y > 790) NewPage();
            gfx!.DrawString(value, font, XBrushes.Black, new XRect(40, y, 510, 16),
                XStringFormats.TopLeft);
            y += 15;
        }
        static string N(decimal? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "unknown";
        var scope = payload.Projection.Scope;
        Line($"MEALTRACE MONTHLY REPORT — {view}");
        Line($"Kỳ báo cáo / Period: {scope.PeriodStart:yyyy-MM-dd} – {scope.PeriodEnd:yyyy-MM-dd}");
        Line($"Lớp / Classes: {string.Join(", ", scope.ClassIds)}");
        Line($"Bữa ăn / Meals: {string.Join(", ", scope.MealTypes)}");
        Line($"Năng lượng / Kcal: {N(payload.Totals.Kcal.RoundedTotalIfKnown)}");
        Line($"Protein (g): {N(payload.Totals.ProteinG.RoundedTotalIfKnown)}");
        Line($"Chất béo / Fat (g): {N(payload.Totals.FatG.RoundedTotalIfKnown)}");
        Line($"Carbohydrate (g): {N(payload.Totals.CarbG.RoundedTotalIfKnown)}");
        Line($"{(view == "AS_APPROVED" ? "Người duyệt / Approved by" : "Người tính lại / Recomputed by")}: {actor}; time: {eventAt.ToUniversalTime():O}");
        Line($"SHA-256: {hash}");
        Line($"Algorithm version: {payload.AlgorithmVersion}; rounding version: {roundingVersion}");
        if (view == "RECOMPUTED")
            Line($"Approved by: {approvedBy}; approved at: {approvedAt?.ToUniversalTime():O}; approved SHA-256: {approvedHash}");
        if (reason is not null) Line($"Lý do / Reason: {reason}");
        if (validAt is not null) Line($"ValidAt: {validAt.Value.ToUniversalTime():O}; KnownAt: {knownAt!.Value.ToUniversalTime():O}");
        if (referenceStatus is not null) Line($"Reference status: {referenceStatus}");
        if (view == "RECOMPUTED" && comparison is not null)
        {
            Line("So sánh bản duyệt và bản tính lại / Recomputed comparison:");
            foreach (var delta in comparison.NutrientDeltas)
                Line($"Delta {delta.Nutrient}: approved {N(delta.Approved)}; recomputed {N(delta.Recomputed)}; delta {N(delta.Delta)}");
            foreach (var diff in comparison.InputDifferences)
            {
                var classSuffix = diff.ClassId is { } c ? $" class {c}" : string.Empty;
                var reasonSuffix = string.IsNullOrWhiteSpace(diff.Reason) ? string.Empty : $"; reason: {diff.Reason}";
                Line($"Diff [{diff.Kind}] input {diff.InputId}{classSuffix}: {diff.ApprovedValue ?? "-"} -> {diff.RecomputedValue ?? "-"}{reasonSuffix}");
            }
        }
        Line("Nguồn thực phẩm / Physical source trace:");
        foreach (var meal in payload.Projection.Meals)
        {
            Line($"{meal.Date:yyyy-MM-dd} {meal.MealType} class {meal.ClassId}; serving {meal.Serving?.Id}; pinned settlement {meal.PinnedSettlement?.Id}; latest settlement {meal.LatestSettlement?.Id}");
            foreach (var use in meal.Serving?.Dishes.SelectMany(x => x.IngredientUses) ?? [])
            {
                Line($"Input {use.Id}; nutrient revision {use.NutrientVersionId}; weight basis {use.WeightBasis}; quantity {N(use.Quantity)} {use.Unit}");
                if (use.Nutrition is { } nutrition)
                {
                    Line($"Factors per 100g: kcal {N(nutrition.KcalPer100G)}; protein {N(nutrition.ProteinPer100G)}; fat {N(nutrition.FatPer100G)}; carb {N(nutrition.CarbPer100G)}; edible fraction {N(nutrition.EdibleFraction)}; grams/ml {N(nutrition.GramsPerMl)}");
                    Line($"Use weights: gross {N(nutrition.GrossGrams)}g; density {N(nutrition.DensityApplied)}; edible {N(nutrition.EdibleGrams)}g");
                    Line($"Use contribution: kcal {N(nutrition.Kcal)}; protein {N(nutrition.ProteinG)}g; fat {N(nutrition.FatG)}g; carb {N(nutrition.CarbG)}g");
                }
                foreach (var allocation in use.Allocations)
                    Line($"Source {allocation.SourceEntryVersionId}; supplier revision {allocation.Source?.SupplierRevisionId}; supplier {allocation.Source?.SupplierName}; receipt {allocation.Source?.ReferenceDate:yyyy-MM-dd}; lot {allocation.Source?.LotRef}; quantity {N(allocation.Quantity)} {allocation.Unit}");
            }
        }
        gfx?.Dispose();
        using var output = new MemoryStream();
        pdf.Save(output, false);
        return output.ToArray();
    }
}
