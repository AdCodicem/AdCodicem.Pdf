using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures what the first number <see cref="PdfDocument.AddObject"/> gives costs (#654): every object the index defines read
/// once for the numbers its references name, on the largest committed document, the 1000-page journal ReportLab writes.
/// </summary>
/// <remarks>
/// Each invocation opens the document afresh and records one edit in the iteration's setup, which settles the index, so that
/// what is measured is the scan and the number it gives, nothing the open or the first edit cost. <see cref="SecondObject"/>
/// measures a number given after it, which reads nothing.
/// </remarks>
[MemoryDiagnoser]
public class NumberingBenchmarks
{
    private static readonly PdfReader Reader = new();

    private byte[] _file = [];
    private PdfDocument? _document;

    [GlobalSetup]
    public void Setup() =>
        _file = File.ReadAllBytes(Path.Combine(Corpus.Root, "documents", "stress", "reportlab-journal-1000-pages.pdf"));

    [IterationSetup(Target = nameof(FirstObject))]
    public void OpenAndEdit()
    {
        _document = Reader.Open(_file);
        _document.SetObject(new PdfObjectId(1), _document.GetObject(1));
    }

    [IterationSetup(Target = nameof(SecondObject))]
    public void OpenEditAndAdd()
    {
        OpenAndEdit();
        _ = _document!.AddObject(PdfNull.Instance);
    }

    [IterationCleanup]
    public void Close() => _document?.Dispose();

    [Benchmark(Description = "First AddObject: scan every object"), InvocationCount(1)]
    public int FirstObject() => _document!.AddObject(PdfNull.Instance).Id.Number;

    [Benchmark(Description = "A later AddObject"), InvocationCount(1)]
    public int SecondObject() => _document!.AddObject(PdfNull.Instance).Id.Number;
}
