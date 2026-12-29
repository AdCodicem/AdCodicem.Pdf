using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>What drawing text costs a character, and a generated document a page: nothing allocated for a character, and a page's objects for a page.</summary>
[MemoryDiagnoser]
public class GenerationBenchmarks
{
    private const int Lines = 60;

    private static readonly PdfTextStyle Standard = PdfTextStyle.CreateBuilder().UseStandardFont(PdfStandardFont.TimesRoman).OfSize(9).Build();
    private static readonly PdfTextStyle Registered = PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)"Noto Sans").OfSize(9).Build();
    private static readonly PdfRectangle Area = new(72, 72, 523, 770);

    private readonly PdfGenerator _generator = new(PdfGenerationOptions.Default, new PdfFontRegistry(options => options.AddFont(Path.Combine(Corpus.Root, "..", "fonts", "NotoSans-Regular.ttf"))));
    private string _text = "";

    /// <summary>Gets or sets the pages of the document.</summary>
    [Params(1, 10, 100)]
    public int Pages { get; set; }

    /// <summary>Gets or sets a value indicating whether the text is drawn with a font registered, which is embedded, rather than a standard one.</summary>
    [Params(false, true)]
    public bool Embeds { get; set; }

    /// <summary>Makes a page of French text.</summary>
    [GlobalSetup]
    public void Setup() => _text = string.Concat(Enumerable.Repeat("Les prestations réalisées au cours du mois sont facturées à l’échéance prévue au contrat. ", Lines));

    /// <summary>Draws the text on every page, wrapped, and finishes the document.</summary>
    [Benchmark]
    public int DrawTextOnEveryPage()
    {
        using var document = _generator.Begin(Stream.Null);
        var left = 0;

        for (var i = 0; i < Pages; i++)
        {
            left += document.AddPage(PdfPageSize.A4).DrawText(_text, Area, Embeds ? Registered : Standard).Remaining.Length;
        }

        _ = document.Finish();
        return left;
    }
}
