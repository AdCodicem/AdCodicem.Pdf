using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures annotations and layers (M11) on the corpus's largest document, 1,000 pages: a note and a highlight written on every page, a stamp on every page as an annotation, a
/// thousand notes on one page, and, from a document that has the note and the highlight, the layer of the highlights taken out, every annotation taken out, and every annotation drawn into its page, the
/// layers applied or not, each in the save given; from a guide of 49 pages that Word wrote a section of its layer on each of, that layer taken out of the content; and their listing, walked and as JSON. The same save with no
/// edit is the baseline. <c>AnnotationMemoryTests</c> holds what these saves retain.
/// </summary>
[MemoryDiagnoser]
public class AnnotatedDocumentBenchmarks
{
    private static readonly string s_journal = Path.Combine(Corpus.Root, "documents", "stress", "reportlab-journal-1000-pages.pdf");
    private static readonly string s_guide = Path.Combine(Corpus.Root, "vendor", "opf-format-corpus", "pdfmaker707-word-va-esig-developer-guide.pdf");
    private readonly PdfAnnotator _annotator = new();
    private readonly PdfStamp _stamp = PdfStamp.CreateBuilder().Line("RECEIVED {page}").AtTopRight().Build();
    private byte[] _annotated = [];

    [Params(PdfSaveMode.FullRewrite, PdfSaveMode.Incremental)]
    public PdfSaveMode Mode { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        using var document = new PdfReader().Open(s_journal);
        Annotate(document);
        using var written = new MemoryStream();
        _ = document.Save(written);
        _annotated = written.ToArray();
    }

    [Benchmark(Baseline = true)]
    public long Save() => Saved(s_journal, static document => document.SetInfo(new()));

    [Benchmark]
    public long NoteAndHighlightOnEveryPage() => Saved(s_journal, Annotate);

    [Benchmark]
    public long StampOnEveryPage() => Saved(s_journal, document => _ = _annotator.Stamp(document, _stamp));

    [Benchmark]
    public long ThousandNotesOnOnePage() => Saved(s_journal, document =>
    {
        for (var i = 0; i < 1000; i++)
        {
            _ = _annotator.Add(document, default, PdfNote.At(20 + (i % 40 * 14), 800 - (i / 40 * 28)) with { Contents = "To be checked" });
        }
    });

    [Benchmark]
    public long RemoveLayer() => Annotated(static document => document.Layers.Remove(document.Layers.First()));

    [Benchmark]
    public long RemoveLayerOfContent() => Saved(s_guide, static document => document.Layers.Remove(document.Layers.First()));

    [Benchmark]
    public long RemoveAnnotations() => Annotated(document => _ = _annotator.Remove(document, PdfAnnotationFilter.Default));

    [Benchmark]
    public long Flatten() => Annotated(document => _ = _annotator.Flatten(document));

    [Benchmark]
    public long FlattenWithLayers() => Annotated(document =>
    {
        _ = _annotator.Flatten(document, static options => options.ApplyLayers());
        document.Layers.Flatten(PdfLayerEvent.View);
    });

    [Benchmark]
    public int List()
    {
        using var document = new PdfReader().Open(new MemoryStream(_annotated, writable: false));
        return document.Annotations.Count();
    }

    [Benchmark]
    public int ListAsJson()
    {
        using var document = new PdfReader().Open(new MemoryStream(_annotated, writable: false));
        return document.Annotations.ToJson().Length;
    }

    private void Annotate(PdfDocument document)
    {
        for (var page = 0; page < document.Pages.Count; page++)
        {
            _ = _annotator.Add(document, (PdfPageIndex)page, PdfNote.At(20, 800) with { Contents = "To be checked", Author = "A reviewer" });
            _ = _annotator.Add(document, (PdfPageIndex)page, PdfHighlight.Over(new PdfRectangle(72, 700, 300, 712)) with { Contents = "This clause", Layer = (PdfLayerName)"Review" });
        }
    }

    private long Annotated(Action<PdfDocument> edit)
    {
        using var document = new PdfReader().Open(new MemoryStream(_annotated, writable: false));
        edit(document);
        return document.Save(Stream.Null, new PdfSaveOptions { Mode = Mode }).BytesWritten;
    }

    private long Saved(string file, Action<PdfDocument> edit)
    {
        using var document = new PdfReader().Open(file);
        edit(document);
        return document.Save(Stream.Null, new PdfSaveOptions { Mode = Mode }).BytesWritten;
    }
}
