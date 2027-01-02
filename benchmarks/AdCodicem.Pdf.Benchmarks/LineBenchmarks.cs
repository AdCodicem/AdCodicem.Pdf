using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Text.Lines;
using AdCodicem.Pdf.Hyphenation;
using AngleSharp.Html.Parser;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Measures what it costs to put a paragraph in lines, by the character, its words being shaped or found again, and however long it is.</summary>
[MemoryDiagnoser]
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The runner calls Cleanup, not Dispose.")]
public class LineBenchmarks
{
    private InlineLayout _lines = null!;
    private readonly NoFloats _room = new(680);
    private BlockLayout _boxes = null!;
    private InlineContent _paragraph = null!;
    private InlineContent _justified = null!;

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
        _lines = new InlineLayout(fonts, new PdfHyphenator(), guard, findings, cache: null, CancellationToken.None);
        _boxes = new BlockLayout(_lines, CancellationToken.None);
        var resolver = new StyleResolver(new StyleEnvironment(guard, SilentCssReport.Instance), new RegisteredFontMeasures(fonts), 800, 1000);
        var source = new BoxSource(new HtmlParser().ParseDocument(string.Empty).DocumentElement, Language == "French" ? "fr" : "he");
        _paragraph = ParagraphOf(string.Empty);
        _justified = ParagraphOf("text-align: justify; hyphens: auto");

        InlineContent ParagraphOf(string declarations)
        {
            using var tree = CssParser.ParseDeclarations(declarations, new CssSource("style"), SilentCssReport.Instance);
            var read = new List<StyleDeclaration>();
            new DeclarationReader(SilentCssReport.Instance).Read(tree, tree.Roots, read);
            var style = resolver.Resolve([.. read.Select(static one => new CascadedDeclaration(one, new CascadeLevel(CascadeOrigin.Author, 1)))], parent: null);

            return new InlineContent(style, SampleTexts.Repeat(Language, Length), [new InlineText(0, Length, style, source)], around: null);
        }
    }

    [GlobalCleanup]
    public void Cleanup() => _lines.Dispose();

    /// <summary>Puts it in lines of about ninety characters, each let go once it is made.</summary>
    /// <returns>How many lines it takes.</returns>
    [Benchmark(Baseline = true)]
    public int LayOut() => LayOut(_paragraph);

    /// <summary>Puts it in the same lines, filled, and its words cut at their end where its language is known.</summary>
    /// <returns>How many lines it takes.</returns>
    [Benchmark]
    public int Justify() => LayOut(_justified);

    private int LayOut(InlineContent paragraph)
    {
        var count = 0;

        foreach (var _ in _lines.LayOut(paragraph, default, new ContainingBlock(LayoutUnit.Of(680), null), _room, _boxes))
        {
            count++;
        }

        return count;
    }

    /// <summary>Finds how narrow and how wide it may be, as a cell of a table has it asked.</summary>
    /// <returns>Both.</returns>
    [Benchmark]
    public object Measure() => _lines.Measure(_paragraph, null, _boxes);
}
