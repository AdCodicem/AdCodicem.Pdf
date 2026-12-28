using AdCodicem.Pdf.Fonts;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>What the fonts the library carries cost to register: the core's one, for a registry given none, and the twelve of the set.</summary>
[MemoryDiagnoser]
public class LiberationFontBenchmarks
{
    private Action<PdfFontRegistryOptionsBuilder> _configure = null!;

    /// <summary>Gets or sets a value indicating whether the set is registered, or no font.</summary>
    [Params(false, true)]
    public bool IsSet { get; set; }

    /// <summary>Chooses what is registered.</summary>
    [GlobalSetup]
    public void Setup() => _configure = options => _ = IsSet ? options.AddLiberationFonts() : options;

    /// <summary>Decompresses the fonts and reads them.</summary>
    [Benchmark]
    public int Build() => new PdfFontRegistry(_configure).Faces.Count;
}
