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

/// <summary>Measures what it costs to put a paragraph in lines, by the character, its words being shaped or found again, and however long it is.</summary>
[MemoryDiagnoser]
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The runner calls Cleanup, not Dispose.")]
public class LineBenchmarks
{
    private InlineLayout _lines = null!;
    private BlockLayout _boxes = null!;
    private InlineContent _paragraph = null!;

    /// <summary>Gets or sets how long the paragraph is: as most are, and one that goes on for a hundred pages.</summary>
    [Params(1_000, 300_000)]
    public int Length { get; set; }

    /// <summary>Gets or sets what it is in: one that is read from left to right, or a text whose numbers and names are not read as its letters are.</summary>
    [Params("French", "Hebrew")]
    public string Language { get; set; } = null!;

    [GlobalSetup]
    public void Setup()
    {
        var fonts = new PdfFontRegistry(static fonts => fonts.AddLiberationFonts());
        var findings = new RenderFindings(0);
        var guard = new LimitGuard(PdfRenderOptions.Default, findings);
        _lines = new InlineLayout(fonts, guard, findings, cache: null, CancellationToken.None);
        _boxes = new BlockLayout(_lines, CancellationToken.None);
        var style = new StyleResolver(new StyleEnvironment(guard, SilentCssReport.Instance), new RegisteredFontMeasures(fonts), 800, 1000).Resolve([], parent: null);
        var source = new BoxSource(new HtmlParser().ParseDocument(string.Empty).DocumentElement, "fr");
        _paragraph = new InlineContent(style, SampleTexts.Repeat(Language, Length), [new InlineText(0, Length, style, source)], around: null);
    }

    [GlobalCleanup]
    public void Cleanup() => _lines.Dispose();

    /// <summary>Puts it in lines of about ninety characters, each let go once it is made.</summary>
    /// <returns>How many lines it takes.</returns>
    [Benchmark(Baseline = true)]
    public int LayOut()
    {
        var count = 0;

        foreach (var _ in _lines.LayOut(_paragraph, default, new ContainingBlock(LayoutUnit.Of(680), null), NoFloats.Instance, _boxes))
        {
            count++;
        }

        return count;
    }

    /// <summary>Finds how narrow and how wide it may be, as a cell of a table has it asked.</summary>
    /// <returns>Both.</returns>
    [Benchmark]
    public object Measure() => _lines.Measure(_paragraph, null, _boxes);

    /// <summary>The room of lines that no float is beside.</summary>
    private sealed class NoFloats : ILineSpace
    {
        internal static readonly NoFloats Instance = new();

        public FloatRoom Find(LayoutUnit top, LayoutUnit height) => new(LayoutUnit.Zero, LayoutUnit.Of(680), Until: null, IsNarrowed: false);

        public LayoutUnit WidthOf(InlineAside aside) => LayoutUnit.Zero;

        public void Place(InlineAside aside, LayoutUnit top, LayoutUnit left)
        {
        }

        public LayoutUnit Clear(Keyword sides, LayoutUnit top) => top;
    }
}
