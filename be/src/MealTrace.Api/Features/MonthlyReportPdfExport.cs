using System.Globalization;
using MealTrace.Application.Features.Reports.Draft;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace MealTrace.Api.Features;

public static class MonthlyReportPdfExport
{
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

    public static byte[] Write(string view, string hash, string actor, DateTimeOffset eventAt,
        MonthlyReportPayload payload, string? reason = null,
        DateTimeOffset? validAt = null, DateTimeOffset? knownAt = null,
        string? referenceStatus = null, string? approvedBy = null,
        DateTimeOffset? approvedAt = null, string? approvedHash = null)
    {
        if (GlobalFontSettings.FontResolver is null)
            GlobalFontSettings.FontResolver = new NotoFontResolver();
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
            var words = value.Split(' ');
            var current = "";
            foreach (var word in words)
            {
                var candidate = current.Length == 0 ? word : current + " " + word;
                if (gfx!.MeasureString(candidate, font).Width > width && current.Length > 0)
                {
                    Draw(current);
                    current = word;
                }
                else current = candidate;
            }
            if (current.Length > 0) Draw(current);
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
        if (view == "RECOMPUTED")
            Line($"Approved by: {approvedBy}; approved at: {approvedAt?.ToUniversalTime():O}; approved SHA-256: {approvedHash}");
        if (reason is not null) Line($"Lý do / Reason: {reason}");
        if (validAt is not null) Line($"ValidAt: {validAt.Value.ToUniversalTime():O}; KnownAt: {knownAt!.Value.ToUniversalTime():O}");
        if (referenceStatus is not null) Line($"Reference status: {referenceStatus}");
        Line("Nguồn thực phẩm / Physical source trace:");
        foreach (var meal in payload.Projection.Meals)
        {
            Line($"{meal.Date:yyyy-MM-dd} {meal.MealType} class {meal.ClassId}; serving {meal.Serving?.Id}");
            foreach (var use in meal.Serving?.Dishes.SelectMany(x => x.IngredientUses) ?? [])
            {
                Line($"Input {use.Id}; nutrient revision {use.NutrientVersionId}; quantity {N(use.Quantity)} {use.Unit}");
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
