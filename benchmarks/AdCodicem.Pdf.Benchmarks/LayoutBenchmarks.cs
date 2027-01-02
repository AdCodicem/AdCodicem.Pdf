using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Text.Lines;
using AngleSharp.Html.Parser;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Measures what a line costs once the fonts were read and its words shaped: to be found, which allocates nothing, and to be made, which allocates what is drawn of it.</summary>
[MemoryDiagnoser]
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The runner calls Cleanup, not Dispose.")]
public class LayoutBenchmarks
{
    /// <summary>As long as a text may be for all its glyphs to be kept at once.</summary>
    private const int Length = LineText.MostKept;

    private InlineLayout _lines = null!;
    private BlockLayout _boxes = null!;
    private InlineContent _paragraph = null!;
    private LineFinder _finder = null!;
    private NoFloats _room = null!;

    /// <summary>Gets or sets how wide the lines are, in pixels: as those of a page, and as those of a narrow column, which are ten times as many.</summary>
    [Params(680, 68)]
    public int Width { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var fonts = new PdfFontRegistry(static fonts => fonts.AddLiberationFonts());
        var findings = new RenderFindings(0);
        var guard = new LimitGuard(PdfRenderOptions.Default, findings);
        _lines = new InlineLayout(fonts, hyphenator: null, guard, findings, cache: null, CancellationToken.None);
        _boxes = new BlockLayout(_lines, CancellationToken.None);
        var style = new StyleResolver(new StyleEnvironment(guard, SilentCssReport.Instance), new RegisteredFontMeasures(fonts), 800, 1000).Resolve([], parent: null);
        var source = new BoxSource(new HtmlParser().ParseDocument(string.Empty).DocumentElement, "fr");
        _paragraph = new InlineContent(style, SampleTexts.Repeat("French", Length), [new InlineText(0, Length, style, source)], around: null);
        _room = new NoFloats(Width);
        _finder = _lines.FinderOf(_paragraph, new ContainingBlock(LayoutUnit.Of(Width), null), _boxes);

        Console.WriteLine($"// {Find()} lines");
    }

    [GlobalCleanup]
    public void Cleanup() => _lines.Dispose();

    /// <summary>Finds where each line ends.</summary>
    /// <returns>How many there are.</returns>
    [Benchmark(Baseline = true)]
    public int Find()
    {
        var count = 0;

        for (int? start = 0; start is { } place && _finder.Find(place, Width, indent: 0, mayHyphenate: false) is { } end; start = end.IsLast ? null : end.Place)
        {
            count++;
        }

        return count;
    }

    /// <summary>Makes each line, let go once it is made.</summary>
    /// <returns>How many there are.</returns>
    [Benchmark]
    public int LayOut() => _lines.LayOut(_paragraph, default, new ContainingBlock(LayoutUnit.Of(Width), null), _room, _boxes).Count();
}
