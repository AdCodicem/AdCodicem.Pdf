using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures many annotations put on one page of a tagged document, a call each (#1465): a call copies the references the page and its structure hold, and
/// goes through nothing they lead to, so that one costs little more after thousands than after a few.
/// </summary>
[MemoryDiagnoser]
public class AnnotationBenchmarks
{
    private readonly PdfAnnotator _annotator = new();
    private byte[] _file = [];

    /// <summary>Gets or sets how many annotations are put.</summary>
    [Params(500, 4000)]
    public int Count { get; set; }

    [GlobalSetup]
    public void Setup() => _file = File.ReadAllBytes(Path.Combine(Corpus.Root, "documents", "invoice", "libreoffice-invoice-fr.pdf"));

    [Benchmark]
    public int HighlightsOnAPage()
    {
        using var document = new PdfReader().Open(_file);

        for (var i = 0; i < Count; i++)
        {
            var (x, y) = (20 + (i % 100), 20 + (i / 100));
            _ = _annotator.Add(document, default, PdfHighlight.Over(new PdfRectangle(x, y, x + 10, y + 10)));
        }

        return document.Pages.Count;
    }
}
