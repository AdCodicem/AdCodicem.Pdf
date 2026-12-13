using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures settling the index of a valid file of classic tables alone whose index holds free rows past object 0 (#798):
/// whether those rows hide a hybrid file's object streams is answered there (#635).
/// </summary>
/// <remarks>
/// <para>
/// The file is the committed Distiller 6 bibliography, 258 KB in four classic tables, with free rows past object 0. It
/// spells the name <c>/XRef</c> nowhere: the question is answered by a search for its bytes, where it once took the scan
/// for objects, whose memo the document then held.
/// </para>
/// <para>
/// Opening alone is measured beside it, so that the difference is what settling costs.
/// </para>
/// </remarks>
[MemoryDiagnoser]
public class FreeRowSettlingBenchmarks
{
    private static readonly PdfReader Reader = new();

    private byte[] _document = [];

    [GlobalSetup]
    public void Setup() =>
        _document = File.ReadAllBytes(Path.Combine(Corpus.Root, "vendor", "opf-format-corpus", "distiller6-pscript5-va-bariatric-bibliography.pdf"));

    [Benchmark(Baseline = true, Description = "Open a classic file with free rows")]
    public int Open()
    {
        using var document = Reader.Open(_document);
        return document.Diagnostics.Count;
    }

    [Benchmark(Description = "Open it and settle its index")]
    public int OpenAndSettle()
    {
        using var document = Reader.Open(_document);
        document.Reader.SettleIndex();
        return document.Diagnostics.Count;
    }
}
