using System.IO.Compression;

namespace AdCodicem.Pdf.Fonts;

/// <summary>A face of the Liberation set, held in the assembly as the release's own file compressed with Brotli (ADR 73).</summary>
/// <param name="FileName">The name of the release's file.</param>
/// <param name="Length">The length of the release's file.</param>
internal sealed record LiberationFace(string FileName, int Length)
{
    /// <summary>Gets the twelve faces: Sans, Serif and Mono, each regular, bold, italic and bold italic.</summary>
    public static IReadOnlyList<LiberationFace> All { get; } =
    [
        new("LiberationSans-Regular.ttf", 410_712),
        new("LiberationSans-Bold.ttf", 414_456),
        new("LiberationSans-Italic.ttf", 415_816),
        new("LiberationSans-BoldItalic.ttf", 408_996),
        new("LiberationSerif-Regular.ttf", 393_576),
        new("LiberationSerif-Bold.ttf", 370_096),
        new("LiberationSerif-Italic.ttf", 375_632),
        new("LiberationSerif-BoldItalic.ttf", 376_772),
        new("LiberationMono-Regular.ttf", 319_508),
        new("LiberationMono-Bold.ttf", 307_996),
        new("LiberationMono-Italic.ttf", 281_536),
        new("LiberationMono-BoldItalic.ttf", 284_068),
    ];

    /// <summary>Reads the release's file.</summary>
    public byte[] Read()
    {
        using var compressed = typeof(LiberationFace).Assembly.GetManifestResourceStream(FileName + ".br")!;
        using var stream = new BrotliStream(compressed, CompressionMode.Decompress);
        var file = new byte[Length];
        stream.ReadExactly(file);
        return file;
    }
}
