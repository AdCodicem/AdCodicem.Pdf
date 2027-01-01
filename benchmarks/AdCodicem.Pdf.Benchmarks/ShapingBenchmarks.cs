using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Text;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Measures what the glyphs of a text cost, by the character: shaped by HarfBuzz, and found again in the cache, which allocates nothing but the runs the caller asks for.</summary>
[MemoryDiagnoser]
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The runner calls Cleanup, not Dispose.")]
public class ShapingBenchmarks
{
    /// <summary>What a line or two have: the text the lines of a paragraph are first measured in.</summary>
    private const int Length = 1000;

    private readonly List<TextRun> _runs = [];
    private PdfFontRegistry _fonts = null!;
    private TextShaper _shaper = null!;
    private TextShaper _uncached = null!;
    private string _text = string.Empty;
    private byte[] _levels = [];
    private TextPart[] _parts = [];

    /// <summary>Gets or sets what the text is.</summary>
    [Params("French", "Arabic")]
    public string Kind { get; set; } = string.Empty;

    [GlobalSetup]
    public void Setup()
    {
        var directory = Path.Combine(Corpus.Root, "..", "fonts");
        _fonts = new PdfFontRegistry(fonts => fonts.AddFont(Path.Combine(directory, "NotoSans-Regular.ttf")).AddFont(Path.Combine(directory, "NotoSansArabic-Sample.ttf")).UseForSerif((PdfFontFamily)"Noto Sans"));
        _shaper = new TextShaper(_fonts, ShapingLimit.Default);
        _uncached = new TextShaper(_fonts, ShapingLimit.Default, new ShapeCache(0));
        _text = SampleTexts.Repeat(Kind, Length);
        _levels = new byte[Length];
        BidiLevels.Resolve(_text, BidiDirection.LeftToRight, _levels, out _);
        var environment = new StyleEnvironment(new LimitGuard(PdfRenderOptions.Default, new RenderFindings(0)), SilentCssReport.Instance);
        _parts = [new TextPart(Length, new StyleResolver(environment, new RegisteredFontMeasures(_fonts), 800, 1000).Initial, "")];
        _ = Found();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _shaper.Dispose();
        _uncached.Dispose();
    }

    /// <summary>Has HarfBuzz shape it.</summary>
    /// <returns>How many runs it makes.</returns>
    [Benchmark(Baseline = true, OperationsPerInvoke = Length)]
    public int Shaped() => Shape(_uncached);

    /// <summary>Finds its glyphs again.</summary>
    /// <returns>How many runs it makes.</returns>
    [Benchmark(OperationsPerInvoke = Length)]
    public int Found() => Shape(_shaper);

    private int Shape(TextShaper shaper)
    {
        _runs.Clear();
        shaper.Shape(_text.AsMemory(), _levels, _parts, _runs);

        return _runs.Count;
    }
}
