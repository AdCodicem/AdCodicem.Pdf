using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures M07's image volume (#1118): a page for each of a hundred copies of the corpus's largest JPEG, given as files, planned
/// and written, its metadata kept or stripped. What it allocates follows the images' headers, not their data.
/// </summary>
/// <remarks>The copies differ in a comment, so that none is another's duplicate.</remarks>
[MemoryDiagnoser]
public class ImagePageBenchmarks
{
    private const int Images = 100;

    private readonly PdfAssembler _assembler = new();
    private string _directory = null!;
    private PdfAssemblyPart[] _parts = null!;

    [Params(PdfImageMetadataPolicy.Keep, PdfImageMetadataPolicy.Strip)]
    public PdfImageMetadataPolicy Metadata { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        using var document = new PdfReader().Open(Path.Combine(Corpus.Root, "vendor", "eu-publications", "pdflib-oj-exchange-rates-greek.pdf"));
        var image = document.ObjectNumbers.Select(number => document.GetObject(number)).OfType<PdfStream>()
            .First(stream => stream.Dictionary.GetName(PdfName.Filter)?.Value == "DCTDecode").GetRawBytes().ToArray();
        _directory = Directory.CreateTempSubdirectory("adcodicem-images-").FullName;
        _parts = new PdfAssemblyPart[Images];

        for (var i = 0; i < Images; i++)
        {
            var path = Path.Combine(_directory, $"{i}.jpg");
            File.WriteAllBytes(path, [.. image[..2], 0xFF, 0xFE, 0, 3, (byte)i, .. image[2..]]);
            _parts[i] = PdfAssemblyPart.FromImage(path, new PdfImagePageOptions { Metadata = Metadata });
        }
    }

    [GlobalCleanup]
    public void Cleanup() => Directory.Delete(_directory, recursive: true);

    [Benchmark]
    public int PlanAndWriteAVolume() => _assembler.Write(_assembler.Analyze(_parts), Stream.Null).Entries.Count;
}
