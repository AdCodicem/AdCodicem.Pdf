using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Measures what it costs to lay out a document on the pages it takes, each let go once it is made, and says what is kept of them.</summary>
/// <remarks>Sections of two blocks and a paragraph each, made when they are asked for, with lines of a width and a height of their own: no letter is shaped.</remarks>
[MemoryDiagnoser]
public class PaginationBenchmarks
{
    private const int LinesEach = 11;

    private ComputedStyle _style = null!;
    private BoxSource _source;

    /// <summary>Gets or sets how many pages the document takes.</summary>
    [Params(10, 100, 1_000)]
    public int Pages { get; set; }

    /// <summary>Makes the style all have, and says what is kept of the pages gone by.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var resolver = new StyleResolver(new StyleEnvironment(new LimitGuard(PdfRenderOptions.Default, new RenderFindings(0)), SilentCssReport.Instance), new AssumedMeasures(), 800, 1000);
        _style = resolver.Resolve([], parent: null);
        _source = new BoxSource(new HtmlParser().ParseDocument(string.Empty).DocumentElement, string.Empty);

        var (count, first, most) = (0, 0L, 0L);

        foreach (var _ in Document())
        {
            if (++count % Math.Max(Pages / 10, 1) == 0)
            {
                var live = GC.GetTotalMemory(forceFullCollection: true);
                (first, most) = (first == 0 ? live : first, Math.Max(most, live));
            }
        }

        Console.WriteLine($"// {count} pages; {most - first} bytes more were kept on one of them than on the first");
    }

    /// <summary>Lays out the document.</summary>
    /// <returns>How many pages it took.</returns>
    [Benchmark]
    public int Paginate() => Document().Count();

    // A section takes 220 of the 880 pixels of a page.
    private IEnumerable<LaidOutPage> Document()
    {
        var root = BlockOf(Enumerable.Range(0, Pages * 4).Select(_ => BlockOf([BlockOf([ParagraphOf()])])));

        return new Paginator(new BlockLayout(new EvenLines(), CancellationToken.None), new EvenSheets(), new BreakReport(new RenderFindings(0), Locate), new LimitGuard(PdfRenderOptions.Default, new RenderFindings(0)), Locate, new FixedBoxes()).Paginate(root);

        static HtmlLocation Locate(IElement element) => new("benchmark", 1, 1);
    }

    private BlockBox BlockOf(IEnumerable<Box> boxes) => new(_style, _source, BlockKind.Flow, new BlockChildren(boxes));

    private BlockBox ParagraphOf() => new(_style, _source, BlockKind.Flow, new InlineContent(_style, string.Empty, [], around: null));

    private sealed class EvenLines : IInlineLayout
    {
        public IntrinsicSizes Measure(InlineContent content, LayoutUnit? height, BlockLayout boxes) => default;

        public IEnumerable<PlacedLine> LayOut(InlineContent content, InlinePlace from, ContainingBlock around, ILineSpace space, BlockLayout boxes)
        {
            var height = LayoutUnit.Of(20);
            var top = LayoutUnit.Zero;

            for (var line = from.Lines; line < LinesEach; line++)
            {
                yield return new PlacedLine(LayoutUnit.Zero, top, new LineFragment(around.Width, height, [], LayoutUnit.Of(15), new InlinePlace(0, line + 1, Hyphens: 0, Item: 0)));

                top += height;
            }
        }
    }

    private sealed class EvenSheets : IPageSheets
    {
        public PageSheet Of(PageTraits page, IElement first) => new(800, 1000, new EdgeLengths(60, 60, 60, 60), default, default, PdfPageRotation.None);

        public void LetGoBefore(IElement first)
        {
        }
    }

    private sealed class AssumedMeasures : IFontMeasures
    {
        public FontRatios RatiosOf(FontGroup font, CssSteps steps) => FontRatios.Assumed;
    }
}
