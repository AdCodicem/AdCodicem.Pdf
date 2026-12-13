using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures what validating a document costs on top of opening it, under the structural profile.
/// </summary>
/// <remarks>
/// The baseline M02's exit criterion asks for: as the profile gains rules slice by slice, this says what each
/// one costs. The first benchmark validates a document opened outside the measurement, whose objects the reader
/// has cached by then: the numbers are the rules' alone. The second opens the document and validates it, every
/// object read for the first time — what a caller validating a file it has not read pays, from slice 3 on, since
/// the object and page tree rules resolve what the trailer reaches. The third measures the walk the rules generated
/// from the Arlington model share alone — every object and value the trailer reaches typed and checked —, on the
/// cached document and its page tree walked beforehand. The last two say what settling the index costs, which validation
/// does once per document before its first rule (#237): the header each entry places read alone, against opening alone.
/// The validation under a live token and a reporter must allocate what the first allocates (ADR 61).
/// </remarks>
[MemoryDiagnoser]
public class ValidationBenchmarks
{
    private static readonly PdfReader Reader = new();

    private readonly PdfValidator _validator = new();
    private readonly CountingProgress _progress = new();
    // A live token, never canceled, shared by every instance and disposed of with the process.
    private static readonly CancellationTokenSource Cancellation = new();
    private PdfDocument? _document;
    private PageTreeWalk? _pages;
    private byte[] _bytes = [];

    [Params(10, 1000)]
    public int PageCount { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _bytes = SyntheticDocument.Create(PageCount, contentBytes: 4096);
        _document = Reader.Open(_bytes);
        _pages = PageTreeWalk.Run(_document);
    }

    [GlobalCleanup]
    public void Cleanup() => _document?.Dispose();

    [Benchmark(Description = "Validate under the structural profile")]
    public int Validate() => _validator.Validate(_document!).Findings.Count;

    [Benchmark(Description = "Validate under the structural profile, a token and a reporter")]
    public int ValidateWithTokenAndReporter() =>
        _validator.Validate(_document!, _progress, Cancellation.Token).Findings.Count;

    [Benchmark(Description = "Type and check the reachable objects against the Arlington model")]
    public int CheckShapes() => ArlingtonWalk.Run(_document!, _pages!).Checked;

    [Benchmark(Description = "Open and validate under the structural profile")]
    public int OpenAndValidate()
    {
        using var document = Reader.Open(_bytes);
        return _validator.Validate(document).Findings.Count;
    }

    [Benchmark(Description = "Open")]
    public int Open()
    {
        using var document = Reader.Open(_bytes);
        return document.ObjectCount;
    }

    [Benchmark(Description = "Open and settle the index")]
    public int OpenAndSettle()
    {
        using var document = Reader.Open(_bytes);
        document.Reader.SettleIndex();
        return document.ObjectCount;
    }
}
