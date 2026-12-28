using System.IO.Compression;

namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>Decompresses <paramref name="source"/>, a Brotli stream, into the whole of <paramref name="destination"/>.</summary>
/// <returns>Whether the stream ends there exactly.</returns>
internal delegate bool BrotliDecompression(ReadOnlySpan<byte> source, Span<byte> destination);

/// <summary>The runtime's Brotli.</summary>
internal static class BrotliDecompressor
{
    /// <inheritdoc cref="BrotliDecompression"/>
    /// <exception cref="PlatformNotSupportedException">The runtime has no Brotli, as a browser's had none.</exception>
    public static bool TryDecompress(ReadOnlySpan<byte> source, Span<byte> destination) =>
        BrotliDecoder.TryDecompress(source, destination, out var written) && written == destination.Length;
}
