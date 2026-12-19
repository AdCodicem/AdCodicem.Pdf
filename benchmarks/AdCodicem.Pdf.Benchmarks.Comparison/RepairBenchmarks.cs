using AdCodicem.Pdf.Benchmarks.Comparison.Libraries;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks.Comparison;

/// <summary>
/// Opens a damaged document — its index gone or its offsets shifted — and writes a sound one: the index rebuilt from the
/// objects, then every object written anew.
/// </summary>
/// <remarks>
/// AdCodicem.Pdf repairs through <c>PdfRepairer</c>: a rebuild, the full rewrite the others write, and the conservative
/// repair, an incremental update over the original bytes that no other library offers; and a rebuild whose analysis leaves
/// out the content rules, which decode every stream to report the data lost (#1069). iText and PdfPig rebuild the index
/// as they open the file, then rewrite it as <see cref="RewriteBenchmarks"/> does; PDFsharp does not rebuild an index, and
/// its row shows where it gives up.
/// </remarks>
[MemoryDiagnoser]
public class RepairBenchmarks
{
    private byte[] _bytes = [];

    [ParamsSource(nameof(Documents))]
    public string Document { get; set; } = "";

    public static IEnumerable<string> Documents => ComparisonDocuments.DamagedNames;

    [GlobalSetup]
    public void Setup() => _bytes = ComparisonDocuments.LoadDamaged(Document);

    [Benchmark(Baseline = true, Description = "AdCodicem.Pdf (rebuild)")]
    public long AdCodicem() => AdCodicemScenarios.Repair(_bytes, new CountingStream(), rebuild: true);

    [Benchmark(Description = "AdCodicem.Pdf (conservative)")]
    public long AdCodicemConservative() => AdCodicemScenarios.Repair(_bytes, new CountingStream(), rebuild: false);

    [Benchmark(Description = "AdCodicem.Pdf (rebuild, content not checked)")]
    public long AdCodicemWithoutContent() => AdCodicemScenarios.Repair(_bytes, new CountingStream(), rebuild: true, checkContent: false);

    [Benchmark(Description = "PdfPig (rebuilds page by page)")]
    public long PdfPig() => PdfPigScenarios.Rewrite(_bytes, new CountingStream());

    [Benchmark(Description = "PDFsharp")]
    public long PdfSharp() => PdfSharpScenarios.Rewrite(_bytes, new CountingStream());

    [Benchmark(Description = "iText")]
    public long IText() => ITextScenarios.Rewrite(_bytes, new CountingStream());
}
