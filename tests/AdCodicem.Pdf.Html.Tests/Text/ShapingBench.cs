using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Tests.Style;
using AdCodicem.Pdf.Html.Text;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>Shapes texts whose look is written as in a <c>style</c> attribute, with the fonts of the tests and the Liberation ones.</summary>
internal sealed class ShapingBench : IDisposable
{
    /// <summary>Liberation first, for the generic families; then Noto Sans, Noto Sans Arabic, a sample of Noto Sans CJK and STIX.</summary>
    internal static readonly PdfFontRegistry Fonts = new(static fonts => fonts
        .AddLiberationFonts()
        .AddFont(TestFonts.PathOf(TestFonts.NotoSans))
        .AddFont(TestFonts.PathOf(TestFonts.NotoSansArabic))
        .AddFont(TestFonts.PathOf(TestFonts.NotoSansCjk))
        .AddFont(TestFonts.PathOf(TestFonts.Stix)));

    private readonly StyleBench _styles = new();

    internal ShapingBench(PdfFontRegistry? fonts = null, ShapeCache? cache = null, ShapingLimit? limit = null)
    {
        Cache = cache ?? new ShapeCache();
        Shaper = new TextShaper(fonts ?? Fonts, limit ?? ShapingLimit.Default, Cache);
    }

    internal ShapeCache Cache { get; }

    internal TextShaper Shaper { get; }

    /// <summary>Shapes a text of one look.</summary>
    internal static List<TextRun> Shape(string text, string style, string language = "", bool isRightToLeft = false)
    {
        using var bench = new ShapingBench();

        return bench.Shape(isRightToLeft, (text, style, language));
    }

    internal List<TextRun> Shape(bool isRightToLeft, params (string Text, string Style, string Language)[] parts)
    {
        var text = string.Concat(parts.Select(part => part.Text));
        var levels = new byte[text.Length];
        BidiLevels.Resolve(text, isRightToLeft ? BidiDirection.RightToLeft : BidiDirection.LeftToRight, levels, out _);
        var runs = new List<TextRun>();
        Shaper.Shape(text.AsMemory(), levels, [.. parts.Select(part => new TextPart(part.Text.Length, _styles.Resolve(part.Style), part.Language))], runs);
        HoldTogether(text, runs);

        return runs;
    }

    /// <summary>Shapes a text of one look, until it is stopped.</summary>
    internal void Shape(string text, string style, List<TextRun> runs, CancellationToken cancellationToken) =>
        Shaper.Shape(text.AsMemory(), new byte[text.Length], [new TextPart(text.Length, _styles.Resolve(style), "")], runs, cancellationToken);

    public void Dispose() => Shaper.Dispose();

    /// <summary>The glyphs of a run, by number.</summary>
    internal static int[] Ids(TextRun run) => [.. run.Shaped.Run.Glyphs.ToArray().Select(glyph => glyph.Id)];

    /// <summary>Whatever the text, its runs follow each other from its start to its end, and say what it says.</summary>
    private static void HoldTogether(string text, List<TextRun> runs)
    {
        var at = 0;

        foreach (var run in runs)
        {
            run.Start.Should().Be(at);
            run.Shaped.Run.Text.Should().Be(text.Substring(at, run.Length));
            at += run.Length;
        }

        at.Should().Be(text.Length);
    }
}
