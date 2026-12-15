using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures the logical structure of a document given as a part a page (#944): a flat tagged document of twenty elements a
/// page, each of its pages a part of its own, under <see cref="PdfStructurePolicy.Nest"/> against the same parts with the
/// structure dropped. The document's structure is read once for all its parts, each deriving from it the elements of its own
/// page, so that what the structure adds grows with the parts plus the elements, where reading the whole tree for each part
/// grew with their product: 600 parts took 40 s.
/// </summary>
/// <remarks>
/// What the structure adds takes one step, between 300 and 600 parts, where the document's objects outgrow the reader's
/// cache (8,192 objects): past it, an element is parsed twice — once as the document's structure is read, once as its part
/// writes it — rather than once. The parts' own cost, the same under both policies, grows faster than the parts: each part
/// lists every page of its document (#977).
/// </remarks>
[MemoryDiagnoser]
public class StructureAssemblyBenchmarks
{
    private const int PerPage = 20;

    private readonly PdfAssembler _nest = new(new PdfAssemblyOptions { Structure = PdfStructurePolicy.Nest });
    private readonly PdfAssembler _drop = new(new PdfAssemblyOptions { Structure = PdfStructurePolicy.Drop });
    private PdfDocument _document = null!;
    private IPdfAssemblyPlan _nested = null!;
    private IPdfAssemblyPlan _dropped = null!;

    [Params(150, 300, 600)]
    public int Parts { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _document = new PdfReader().Open(SyntheticDocument.Tagged(Parts, PerPage));
        var parts = Enumerable.Range(0, Parts)
            .Select(page => PdfAssemblyPart.FromDocument(_document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)page)] }))
            .ToList();
        _nested = _nest.Analyze(parts);
        _dropped = _drop.Analyze(parts);
    }

    [GlobalCleanup]
    public void Cleanup() => _document.Dispose();

    [Benchmark(Baseline = true)]
    public int DropTheStructure() => _drop.Write(_dropped, Stream.Null).Entries.Count;

    [Benchmark]
    public int NestEachPartsStructure() => _nest.Write(_nested, Stream.Null).Entries.Count;
}
