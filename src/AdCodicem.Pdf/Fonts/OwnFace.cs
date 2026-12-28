using System.IO.Compression;

namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// The one face the core carries, Liberation Sans Regular, so that a document can be written with an embedded font where the
/// caller registered none: the release's own file, compressed with Brotli (ADR 73). The other eleven are in <c>AdCodicem.Pdf.Fonts</c>.
/// </summary>
internal static class OwnFace
{
    /// <summary>The length of the release's file.</summary>
    private const int Length = 410_712;

    /// <summary>Reads the release's file.</summary>
    public static byte[] Read()
    {
        using var compressed = typeof(OwnFace).Assembly.GetManifestResourceStream("LiberationSans-Regular.ttf.br")!;
        using var stream = new BrotliStream(compressed, CompressionMode.Decompress);
        var file = new byte[Length];
        stream.ReadExactly(file);
        return file;
    }
}
