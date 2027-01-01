using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// The document M08 is accepted on: accented French, its ligatures from runs HarfBuzz shaped, a Cyrillic name the first font lacks, a CJK
/// sample and characters past the first plane, drawn with the test fonts.
/// </summary>
public static class GeneratedSample
{
    /// <summary>A line with a character no font registered has.</summary>
    public const string Missing = "Signé : ก Dupont";

    /// <summary>The run of <c>shaped-runs.json</c> drawn after the lines, with the ligatures.</summary>
    private const string Shaped = "office, fluide, affiche";

    /// <summary>What is drawn with the registry, a line each.</summary>
    private static readonly string[] Drawn =
    [
        "Pièce n° 2 — « Été »",
        "Œuvre reçue\u202F: 1\u00A0234,50 €",
        "M. Жуков, à Paris",
        "東京都渋谷区 𠮷",
        "Soit 𝔸 un ensemble",
    ];

    /// <summary>Gets the lines of the document, each on its own.</summary>
    public static IReadOnlyList<string> Lines { get; } = [.. Drawn, Shaped];

    /// <summary>Generates the document, and a line more where one is given.</summary>
    /// <param name="options">How it is written.</param>
    /// <param name="more">The line.</param>
    /// <param name="reversed">Whether the fonts are registered in the other order.</param>
    /// <param name="changed">What one of the lines drawn with the registry is changed to, from the line and its height; none is changed where it is not given.</param>
    public static (byte[] File, PdfOperationReport Report) Generate(PdfGenerationOptions options, string? more = null, bool reversed = false, Func<string, double, (string Line, double Y)>? changed = null)
    {
        var fonts = Register(reversed);
        var style = PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)"Latin").OfSize(12).Build();
        using var file = new MemoryStream();
        var document = new PdfGenerator(options, fonts).Begin(file);
        var page = document.AddPage(PdfPageSize.A4);
        var y = 760.0;

        foreach (var line in Drawn)
        {
            y -= 30;
            var (drawn, at) = changed?.Invoke(line, y) ?? (line, y);
            page.DrawText(drawn, 72, at, style);
        }

        var run = new ShapedRuns().Runs.Single(run => run.Text == Shaped);
        var face = fonts.Faces.Single(face => face.Family == (PdfFontFamily)"Other");
        page.DrawGlyphs(new PdfGlyphRun(face, run.Text, run.Glyphs), 72, y -= 30, style);

        if (more is not null)
        {
            page.DrawText(more, 72, y - 30, style);
        }

        var report = document.Finish();
        return (file.ToArray(), report);
    }

    /// <summary>Registers fonts whose characters differ, or that the options put in an order for a script, so that theirs changes nothing.</summary>
    private static PdfFontRegistry Register(bool reversed)
    {
        (string File, string Family)[] fonts = [(TestFonts.NotoSansLatin, "Latin"), (TestFonts.NotoSans, "Other"), (TestFonts.NotoSansCjk, "CJK"), (TestFonts.Stix, "Math")];
        return new PdfFontRegistry(options => _ = (reversed ? [.. fonts.Reverse()] : fonts)
            .Aggregate(options, (builder, font) => builder.AddFont(TestFonts.PathOf(font.File), known => known.KnownAs((PdfFontFamily)font.Family)))
            .UseForScript(PdfScript.Cyrillic, (PdfFontFamily)"Other"));
    }
}
