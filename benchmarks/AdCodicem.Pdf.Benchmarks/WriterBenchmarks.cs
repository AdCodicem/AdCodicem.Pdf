using System.Buffers;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Measures what writing costs: serializing objects first (M03 slice 1), the rewrite and the update after.</summary>
/// <remarks>
/// <see cref="SerializeObjects"/> writes the objects of a corpus document, each indirect object's value — a stream's
/// dictionary for a stream —, read once in the setup: the 1000-page journal ReportLab writes, pages, fonts and outlines,
/// and the invoice Word's print driver writes, dense in reals and names. A thousand objects are written an invocation,
/// through one serializer, into one buffer emptied before each, so the figures are per object; the allocation the
/// serializer's first object makes, its stack of containers, is the setup's.
/// </remarks>
[MemoryDiagnoser]
public class WriterBenchmarks
{
    private const int ObjectsPerInvoke = 1_000;

    private readonly ArrayBufferWriter<byte> _output = new(1024 * 1024);
    private readonly PdfObjectSerializer _serializer = new();
    private PdfObject[] _objects = [];

    [Params("stress/reportlab-journal-1000-pages", "invoice/word-print-driver-invoice-fr")]
    public string Document { get; set; } = string.Empty;

    [GlobalSetup]
    public void Setup()
    {
        using var document = PdfDocument.Open(File.ReadAllBytes(Path.Combine(Corpus.Root, "documents", Document + ".pdf")));
        var objects = new List<PdfObject>(document.ObjectCount);

        for (var number = 1; number < document.ObjectCount; number++)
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
    }

    [Benchmark(Description = "Serialize objects", OperationsPerInvoke = ObjectsPerInvoke)]
    public long SerializeObjects()
    {
        var written = 0L;

        for (var i = 0; i < ObjectsPerInvoke; i++)
        {
            _output.ResetWrittenCount();
            _serializer.Write(_objects[i % _objects.Length], _output);
            written += _output.WrittenCount;
        }

        return written;
    }
}
