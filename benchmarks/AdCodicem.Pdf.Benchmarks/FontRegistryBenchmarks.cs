using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Fonts;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>What a font registry costs: building it, and choosing the faces of a text and measuring it, which allocate for a text and not for a character.</summary>
[MemoryDiagnoser]
public class FontRegistryBenchmarks
{
    private static readonly PdfFamilyTextFont Font = PdfTextFont.OfFamily((PdfFontFamily)"STIX");
    private static readonly PdfTextStyle Style = PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)"STIX").OfSize(10).Build();

    private PdfFontRegistryOptions _options = PdfFontRegistryOptions.Default;
    private PdfFontRegistry _fonts = null!;
    private string _text = string.Empty;

    /// <summary>Gets or sets how many times the text says its sentence, of some 100 characters in two fonts.</summary>
    [Params(1, 100)]
    public int Sentences { get; set; }

    /// <summary>Registers two fonts, and warms what measures with them.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var folder = Path.Combine(Corpus.Root, "..", "fonts");
        _options = PdfFontRegistryOptions.CreateBuilder()
            .AddFont(Path.Combine(folder, "STIX-Regular.otf"))
            .AddFont(Path.Combine(folder, "NotoSans-Regular.ttf"))
            .Build();
        _fonts = new PdfFontRegistry(_options);
        _text = string.Concat(Enumerable.Repeat("Le contrat n° 2026-117 prend effet à la signature des deux parties, sous réserve de l’article 12 (договор). ", Sentences));
        _ = Measure();
    }

    /// <summary>Reads the fonts.</summary>
    [Benchmark]
    public int Build() => new PdfFontRegistry(_options).Faces.Count;

    /// <summary>Chooses the faces of the text.</summary>
    [Benchmark]
    public int Resolve() => _fonts.Resolve(_text, Font).Count;

    /// <summary>Measures it.</summary>
    [Benchmark]
    public double Measure() => _fonts.Measure(_text, Style);
}
