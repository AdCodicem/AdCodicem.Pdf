using AdCodicem.Pdf.Benchmarks.Comparison.Libraries;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks.Comparison;

/// <summary>
/// Makes one document of several, the case file this library puts first: each library opens every part from memory and
/// writes the merged document to a stream that counts the bytes and keeps none.
/// </summary>
/// <remarks>
/// <para>
/// By default each library does what its merge does when asked nothing more. AdCodicem.Pdf carries each part's outline,
/// named destinations, form, structure tree, labels and layers, and writes a resource the parts share once; iText's
/// merger carries outlines, and the structure into a tagged document only; PDFsharp and PdfPig copy the pages and their
/// resources. The fidelity check (<c>cli/compare.py</c>) says what each output kept.
/// </para>
/// <para>
/// The pages-only rows do comparable work: AdCodicem.Pdf without deduplication, structure or outlines, iText without
/// tags or outlines. Forms, named destinations and labels still go across in AdCodicem.Pdf's, which has no option to
/// leave them.
/// </para>
/// </remarks>
[MemoryDiagnoser]
public class MergeBenchmarks
{
    private byte[][] _inputs = [];

    [ParamsSource(nameof(Sets))]
    public string Set { get; set; } = "";

    public static IEnumerable<string> Sets => ComparisonDocuments.MergeSetNames;

    [GlobalSetup]
    public void Setup() => _inputs = ComparisonDocuments.LoadMergeSet(Set);

    [Benchmark(Baseline = true, Description = "AdCodicem.Pdf")]
    public long AdCodicem() => AdCodicemScenarios.Merge(_inputs, new CountingStream(), pagesOnly: false);

    [Benchmark(Description = "AdCodicem.Pdf (pages only)")]
    public long AdCodicemPagesOnly() => AdCodicemScenarios.Merge(_inputs, new CountingStream(), pagesOnly: true);

    [Benchmark(Description = "PdfPig")]
    public long PdfPig() => PdfPigScenarios.Merge(_inputs, new CountingStream());

    [Benchmark(Description = "PDFsharp")]
    public long PdfSharp() => PdfSharpScenarios.Merge(_inputs, new CountingStream());

    [Benchmark(Description = "iText")]
    public long IText() => ITextScenarios.Merge(_inputs, new CountingStream(), pagesOnly: false);

    [Benchmark(Description = "iText (pages only)")]
    public long ITextPagesOnly() => ITextScenarios.Merge(_inputs, new CountingStream(), pagesOnly: true);
}
