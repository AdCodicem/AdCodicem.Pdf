using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Asking which configurations show each layer, the layers in the outer loop, which goes back and forth between the configurations (#1448): their lists are kept, so that it costs
/// what looking into them does.
/// </summary>
[MemoryDiagnoser]
public class LayerBenchmarks
{
    private const int Layers = 1_000;
    private PdfDocument _document = null!;

    /// <summary>Gets or sets how many configurations the document has beside its default one.</summary>
    [Params(1, 10)]
    public int Configurations { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var file = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        var layers = string.Concat(Enumerable.Range(4, Layers).Select(static number => $"{number} 0 R "));
        Add($"<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [{layers}] /D << >> /Configs [{string.Concat(Enumerable.Range(0, Configurations).Select(at => $"<< /OFF [{at + 4} 0 R] >> "))}] >> >>");
        Add("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>");

        for (var i = 0; i < Layers; i++)
        {
            Add($"<< /Type /OCG /Name (Layer {i}) >>");
        }

        var start = file.Length;
        _ = file.Append(CultureInfo.InvariantCulture, $"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n").Append(string.Concat(offsets.Select(static offset => $"{offset:D10} 00000 n \n")))
            .Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n");
        _document = new PdfReader().Open(Encoding.ASCII.GetBytes(file.ToString()));

        void Add(string body)
        {
            offsets.Add(file.Length);
            _ = file.Append(CultureInfo.InvariantCulture, $"{offsets.Count} 0 obj\n{body}\nendobj\n");
        }
    }

    [GlobalCleanup]
    public void Cleanup() => _document.Dispose();

    /// <summary>Counts, for each layer, the configurations that show it.</summary>
    [Benchmark]
    public int LayersThenConfigurations()
    {
        var shown = 0;

        foreach (var layer in _document.Layers)
        {
            foreach (var configuration in _document.Layers.Configurations)
            {
                shown += configuration.Shown.Contains(layer) ? 1 : 0;
            }
        }

        return shown;
    }
}
