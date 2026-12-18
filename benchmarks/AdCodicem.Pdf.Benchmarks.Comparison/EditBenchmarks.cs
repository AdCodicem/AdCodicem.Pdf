using AdCodicem.Pdf.Benchmarks.Comparison.Libraries;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks.Comparison;

/// <summary>
/// Turns the first page a quarter clockwise and removes the last — the one-page invoice is only turned —, then saves the
/// document in full: the edit a caller makes to a document it received.
/// </summary>
/// <remarks>
/// AdCodicem.Pdf drops every reference to the page removed — links, outline items, named destinations, structure
/// content, widgets and fields — and reports each; iText removes the page and the outline items that lead to it; PDFsharp
/// takes it out of the page tree. PdfPig edits no page in place and takes no part.
/// </remarks>
[MemoryDiagnoser]
public class EditBenchmarks
{
    private byte[] _bytes = [];

    [ParamsSource(nameof(Documents))]
    public string Document { get; set; } = "";

    public static IEnumerable<string> Documents => ComparisonDocuments.Names;

    [GlobalSetup]
    public void Setup() => _bytes = ComparisonDocuments.Load(Document);

    [Benchmark(Baseline = true, Description = "AdCodicem.Pdf")]
    public long AdCodicem() => AdCodicemScenarios.Edit(_bytes, new CountingStream(), incremental: false);

    [Benchmark(Description = "PDFsharp")]
    public long PdfSharp() => PdfSharpScenarios.Edit(_bytes, new CountingStream());

    [Benchmark(Description = "iText")]
    public long IText() => ITextScenarios.Edit(_bytes, new CountingStream(), incremental: false);
}
