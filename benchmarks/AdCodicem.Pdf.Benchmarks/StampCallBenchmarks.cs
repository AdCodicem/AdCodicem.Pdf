using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures a stamp of its own on each page, by a call each (#1387), over the corpus's largest document, 1,000 pages: as it is, and with one layer,
/// where each call looks for what the mark it puts replaces. The two take as long, as long as a call reads the pages it marks alone.
/// </summary>
[MemoryDiagnoser]
public class StampCallBenchmarks
{
    private readonly PdfStamper _stamper = new();
    private byte[] _file = [];

    /// <summary>Gets or sets a value indicating whether the document has a layer.</summary>
    [Params(false, true)]
    public bool HasLayer { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        using var document = new PdfReader().Open(Path.Combine(Corpus.Root, "documents", "stress", "reportlab-journal-1000-pages.pdf"));

        if (HasLayer)
        {
            var layer = new PdfDictionary();
            layer.Set(PdfName.Type, PdfName.Get("OCG"));
            layer.Set(PdfName.Get("Name"), PdfString.FromText("Layer"));
            var properties = new PdfDictionary();
            properties.Set(PdfName.Get("OCGs"), new PdfArray([document.AddObject(layer)]));
            properties.Set(PdfName.Get("D"), new PdfDictionary());
            var catalog = document.Catalog!.Clone();
            catalog.Set(PdfName.Get("OCProperties"), properties);
            document.SetObject(((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Id, catalog);
        }

        using var output = new MemoryStream();
        _ = document.Save(output);
        _file = output.ToArray();
    }

    [Benchmark]
    public int ACallAPage()
    {
        using var document = new PdfReader().Open(_file);

        for (var page = 0; page < document.Pages.Count; page++)
        {
            _stamper.Stamp(document, PdfStamp.CreateBuilder().Line($"Copy {page}").OnPages((PdfPageIndex)page).Build());
        }

        return document.Pages.Count;
    }
}
