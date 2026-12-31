using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures marks on a document of 1,000 pages with 50 links each, which are read to tell those that are marks: one stamp on every page, seen everywhere and printed only,
/// the latter by a call for each page as well, put and replaced in a layer, and the marks looked for.
/// </summary>
[MemoryDiagnoser]
public class MarkAnnotationBenchmarks
{
    private const int Links = 50;

    private readonly PdfStamper _stamper = new();
    private byte[] _file = [];
    private byte[] _marked = [];

    [GlobalSetup]
    public void Setup()
    {
        using var document = new PdfReader().Open(Path.Combine(Corpus.Root, "documents", "stress", "reportlab-journal-1000-pages.pdf"));

        foreach (var page in document.Pages.ToArray())
        {
            var links = new PdfArray();

            for (var link = 0; link < Links; link++)
            {
                var annotation = new PdfDictionary();
                annotation.Set(PdfName.Type, PdfName.Get("Annot"));
                annotation.Set(PdfName.Subtype, PdfName.Get("Link"));
                annotation.Set(PdfName.Get("Rect"), new PdfArray([PdfInteger.Create(0), PdfInteger.Create(link), PdfInteger.Create(9), PdfInteger.Create(link + 1)]));
                links.Add(document.AddObject(annotation));
            }

            var linked = page.Dictionary.Clone();
            linked.Set(PdfName.Annots, links);
            document.SetObject(page.Id!.Value, linked);
        }

        using var output = new MemoryStream();
        _ = document.Save(output);
        _file = output.ToArray();

        _stamper.Stamp(document, PdfStamp.CreateBuilder().Line("Copy").KnownAs("copy").InLayer("Office").OnlyWhenPrinted().Build());
        using var marked = new MemoryStream();
        _ = document.Save(marked);
        _marked = marked.ToArray();
    }

    [Benchmark(Baseline = true)]
    public void StampSeenEverywhere()
    {
        using var document = new PdfReader().Open(_file);
        _stamper.Stamp(document, PdfStamp.CreateBuilder().Line("Copy").Build());
        _ = document.Save(Stream.Null);
    }

    [Benchmark]
    public void StampPrintedOnly()
    {
        using var document = new PdfReader().Open(_file);
        _stamper.Stamp(document, PdfStamp.CreateBuilder().Line("Copy").OnlyWhenPrinted().Build());
        _ = document.Save(Stream.Null);
    }

    [Benchmark]
    public void StampPrintedOnlyByACallAPage()
    {
        using var document = new PdfReader().Open(_file);

        for (var page = 0; page < document.Pages.Count; page++)
        {
            _stamper.Stamp(document, PdfStamp.CreateBuilder().Line($"Copy {page}").OnPages((PdfPageIndex)page).OnlyWhenPrinted().Build());
        }

        _ = document.Save(Stream.Null);
    }

    [Benchmark]
    public void ReplaceInALayerByACallAPage()
    {
        using var document = new PdfReader().Open(_marked);

        for (var page = 0; page < document.Pages.Count; page++)
        {
            _stamper.Stamp(document, PdfStamp.CreateBuilder().Line($"Copy {page}").KnownAs("copy").InLayer("Office").OnPages((PdfPageIndex)page).OnlyWhenPrinted().Build());
        }

        _ = document.Save(Stream.Null);
    }

    [Benchmark]
    public int Find()
    {
        using var document = new PdfReader().Open(_file);
        return _stamper.Find(document).Count;
    }
}
