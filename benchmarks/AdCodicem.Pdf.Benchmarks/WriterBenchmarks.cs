using System.Buffers;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Measures what writing costs: serializing objects first (M03 slice 1), the rewrite and the update after.</summary>
/// <remarks>
/// <see cref="SerializeObjects"/> writes the objects of a corpus document, each indirect object's value — a stream's
/// dictionary for a stream —, read once in the setup: the 1000-page journal ReportLab writes, a page dictionary and a
/// content stream's for each page, its fonts, the page tree and the document information; and the invoice Word's print
/// driver writes, whose font widths make it dense in integers. A thousand objects are written an invocation, through one
/// serializer, into one buffer emptied before each, going on through the document from where the last invocation stopped,
/// so that every object is written as often and the figures are per object; the allocation the serializer's first object
/// makes, its stack of containers, is the setup's.
/// <para>
/// <see cref="Rewrite"/> saves the same document in full into a stream that keeps nothing, the document opened once and its
/// objects read once in the setup; <see cref="RewriteWithTokenAndReporter"/> saves it under a live token and a reporter,
/// which must allocate what the first allocates (ADR 61); <see cref="RewriteAsync"/> saves it through <c>SaveAsync</c> into a
/// stream that completes none of its writes at once, as a network stream does, and allocates nothing itself
/// (<see cref="YieldingStream"/>): what an asynchronous save costs when the stream makes it wait, the continuations of the
/// frames a wait suspends (#632). Over
/// <c>stress/reportlab-journal-1000-pages</c>, they are the rewrite of the journal M03 holds to its budgets.
/// <see cref="Update"/> and <see cref="UpdateAsync"/> append an incremental update to the same document, its <c>/Info</c>
/// edited through the change set: the file copied a megabyte at a time, then the revision — M03's
/// <c>UpdateTheJournal</c>. <see cref="RewriteAsyncWithTokenAndReporter"/>, <see cref="UpdateWithTokenAndReporter"/> and
/// <see cref="UpdateAsyncWithTokenAndReporter"/> are the three other saves under a live token and a reporter, each to
/// allocate what its form without them allocates.
/// </para>
/// </remarks>
[MemoryDiagnoser]
public class WriterBenchmarks
{
    private static readonly PdfReader Reader = new();

    private const int ObjectsPerInvoke = 1_000;

    private readonly ArrayBufferWriter<byte> _output = new(1024 * 1024);
    private readonly PdfObjectSerializer _serializer = new();
    private PdfObject[] _objects = [];
    private int _next;
    private readonly CountingProgress _progress = new();

    // A live token, never canceled, shared by every instance and disposed of with the process.
    private static readonly CancellationTokenSource Cancellation = new();

    // A stream that keeps nothing, shared likewise: one save writes into it at a time.
    private static readonly YieldingStream Yielding = new();
    private PdfDocument? _document;
    private PdfDocument? _edited;

    // An update that appends the edit of /Info to the file.
    private static readonly PdfSaveOptions Incremental = new() { Mode = PdfSaveMode.Incremental };

    [Params("stress/reportlab-journal-1000-pages", "invoice/word-print-driver-invoice-fr")]
    public string Document { get; set; } = string.Empty;

    [GlobalSetup]
    public void Setup()
    {
        using var document = Reader.Open(File.ReadAllBytes(Path.Combine(Corpus.Root, "documents", Document + ".pdf")));
        var objects = new List<PdfObject>(document.ObjectCount);

        foreach (var number in document.ObjectNumbers)
        {
            var value = document.GetObject(number);

            if (value is not PdfNull)
            {
                objects.Add(value is PdfStream stream ? stream.Dictionary : value);
            }
        }

        _objects = [.. objects];

        foreach (var value in _objects)
        {
            _output.ResetWrittenCount();
            _serializer.Write(value, _output);
        }

        _document = Reader.Open(File.ReadAllBytes(Path.Combine(Corpus.Root, "documents", Document + ".pdf")));
        _ = _document.Save(Stream.Null);
        _ = Yielding.Run(_document.SaveAsync(Yielding));

        _edited = Reader.Open(File.ReadAllBytes(Path.Combine(Corpus.Root, "documents", Document + ".pdf")));
        var info = _edited.Info?.Clone() ?? new PdfDictionary();
        info.Set(PdfName.Get("Title"), PdfString.FromText("Updated"));
        _edited.SetInfo(info);
        _ = _edited.Save(Stream.Null, Incremental);
        _ = Yielding.Run(_edited.SaveAsync(Yielding, Incremental));
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _document?.Dispose();
        _edited?.Dispose();
    }

    [Benchmark(Description = "Update the document, its /Info edited")]
    public long Update() => _edited!.Save(Stream.Null, Incremental).BytesWritten;

    [Benchmark(Description = "Update the document asynchronously into a stream that yields")]
    public long UpdateAsync() => Yielding.Run(_edited!.SaveAsync(Yielding, Incremental)).BytesWritten;

    [Benchmark(Description = "Rewrite the document")]
    public long Rewrite() => _document!.Save(Stream.Null).BytesWritten;

    [Benchmark(Description = "Rewrite the document asynchronously into a stream that yields")]
    public long RewriteAsync() => Yielding.Run(_document!.SaveAsync(Yielding)).BytesWritten;

    [Benchmark(Description = "Rewrite the document under a token and a reporter")]
    public long RewriteWithTokenAndReporter() =>
        _document!.Save(Stream.Null, progress: _progress, cancellationToken: Cancellation.Token).BytesWritten;

    [Benchmark(Description = "Rewrite the document asynchronously under a token and a reporter")]
    public long RewriteAsyncWithTokenAndReporter() =>
        Yielding.Run(_document!.SaveAsync(Yielding, progress: _progress, cancellationToken: Cancellation.Token)).BytesWritten;

    [Benchmark(Description = "Update the document under a token and a reporter")]
    public long UpdateWithTokenAndReporter() =>
        _edited!.Save(Stream.Null, Incremental, _progress, Cancellation.Token).BytesWritten;

    [Benchmark(Description = "Update the document asynchronously under a token and a reporter")]
    public long UpdateAsyncWithTokenAndReporter() =>
        Yielding.Run(_edited!.SaveAsync(Yielding, Incremental, _progress, Cancellation.Token)).BytesWritten;

    [Benchmark(Description = "Serialize objects", OperationsPerInvoke = ObjectsPerInvoke)]
    public long SerializeObjects()
    {
        var written = 0L;

        for (var i = 0; i < ObjectsPerInvoke; i++)
        {
            _output.ResetWrittenCount();
            _serializer.Write(_objects[_next], _output);
            written += _output.WrittenCount;

            if (++_next == _objects.Length)
            {
                _next = 0;
            }
        }

        return written;
    }
}
