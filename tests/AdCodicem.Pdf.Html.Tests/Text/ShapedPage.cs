using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Text;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>A page of lines the shaper and nothing else laid out, for the unit tests and for what other tools say of it.</summary>
internal static class ShapedPage
{
    /// <summary>What a business document asks of a font: ligatures, kerning, digits in columns, small capitals and superiors the font has or lacks, and a name in spaced letters.</summary>
    internal static IReadOnlyList<(string Text, string Style)> Lines { get; } =
    [
        ("Office finance et AVATAR", "font: 12px 'Noto Sans'"),
        ("1 234,50 et 9 876,10", "font: 12px 'Noto Sans'; font-variant-numeric: tabular-nums slashed-zero"),
        ("Conditions Particulières", "font: small-caps 12px 'Noto Sans'"),
        ("Conditions Générales", "font: small-caps 12px serif"),
        ("Straße ß", "font: small-caps 12px serif"),
        ("Note 4 et 12", "font: 12px serif; font-variant-position: super"),
        ("AD CODICEM office", "font: bold 20px sans-serif; letter-spacing: 1.5px"),
        ("Gras et oblique", "font: oblique bold 12px 'Noto Sans'"),
        ("Deux mots\u00A0espacés", "font: 12px serif; word-spacing: 6px"),
        ("東京 2027 e\u0301t\u0327", "font: 12px 'Noto Sans', 'Noto Sans CJK JP'"),
    ];

    /// <summary>Draws lines one under the other, each from the left of its page.</summary>
    internal static (byte[] File, PdfOperationReport Report) Draw(IEnumerable<(string Text, string Style)> lines, PdfGenerationOptions? options = null)
    {
        using var bench = new ShapingBench();
        using var file = new MemoryStream();
        var document = new GeneratedDocument(file, options ?? PdfGenerationOptions.Default, ShapingBench.Fonts);
        var page = (GeneratedCanvas)document.AddPage(PdfPageSize.A4);
        var y = 780d;

        foreach (var (text, style) in lines)
        {
            var x = 72d;

            foreach (var run in bench.Shape(false, (text, style, "fr")))
            {
                run.Draw(page, x, y, PdfColor.Black);
                x += run.Width * 72 / 96;
            }

            y -= 30;
        }

        var report = document.Finish(cancellationToken: TestContext.Current.CancellationToken);

        return (file.ToArray(), report);
    }
}
