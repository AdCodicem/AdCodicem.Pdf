using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures the page of one large PNG file (#1120), 3,000 by 2,000 pixels, planned and written: its data taken as it is, or its
/// samples made again, which is the one place an image costs its pixels. What it allocates follows a row, not the image.
/// </summary>
/// <remarks>The picture is a gradient with a little noise: what compresses as a photograph does rather than as an empty page.</remarks>
[MemoryDiagnoser]
public class PngPageBenchmarks
{
    private const int Width = 3000;
    private const int Height = 2000;

    private readonly PdfAssembler _assembler = new();
    private byte[] _file = null!;

    /// <summary>What the file is.</summary>
    public enum Kind
    {
        /// <summary>Colors alone, not interlaced: the data is the file's.</summary>
        Untouched,

        /// <summary>Colors and an opacity: two streams are made of its samples.</summary>
        Opacity,

        /// <summary>The same, interlaced: each row is put together from seven passes.</summary>
        InterlacedOpacity,
    }

    [Params(Kind.Untouched, Kind.Opacity, Kind.InterlacedOpacity)]
    public Kind File { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var type = File == Kind.Untouched ? 2 : 6;
        var channels = PngFiles.Channels(type);
        var samples = new byte[Width * Height * channels];
        var random = new Random(1);

        for (var i = 0; i < samples.Length; i++)
        {
            var (x, y) = (i / channels % Width, i / channels / Width);
            samples[i] = (byte)(((x + (y * (1 + (i % channels)))) / 16) + random.Next(3));
        }

        _file = PngFiles.File(Width, Height, 8, type, samples, File == Kind.InterlacedOpacity);
    }

    [Benchmark]
    public int PlanAndWriteAPage() => _assembler.Write(_assembler.Analyze([PdfAssemblyPart.FromImage(() => new MemoryStream(_file))]), Stream.Null).Entries.Count;
}
