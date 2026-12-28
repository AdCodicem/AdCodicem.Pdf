using System.Buffers.Binary;

namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>Decodes a web font — WOFF 1.0 or WOFF 2.0 — into the sfnt or the collection it was made from.</summary>
/// <remarks>
/// The data is hostile: every length it gives is checked against the data or against the longest font the caller takes before
/// anything is allocated for it, every count against the stream it reads, and each loop reads a byte at least or is counted by
/// such a number. The metadata and the private data a web font may carry are not read.
/// </remarks>
internal static class WebFontDecoder
{
    private const uint Woff = 0x774F4646;
    private const uint Woff2 = 0x774F4632;

    /// <summary>Whether <paramref name="data"/> starts as a web font does.</summary>
    public static bool IsWebFont(ReadOnlySpan<byte> data) =>
        BinaryPrimitives.TryReadUInt32BigEndian(data, out var signature) && signature is Woff or Woff2;

    /// <summary>Decodes <paramref name="data"/>, which <see cref="IsWebFont"/> tells is a web font.</summary>
    /// <param name="data">The file.</param>
    /// <param name="maxLength">The longest the font may be once decoded.</param>
    /// <param name="brotli">What decompresses WOFF 2.0, or null for the runtime's own.</param>
    public static WebFontDecoding Decode(ReadOnlySpan<byte> data, int maxLength, BrotliDecompression? brotli = null)
    {
        try
        {
            return BinaryPrimitives.ReadUInt32BigEndian(data) == Woff
                ? WoffDecoder.Decode(data, maxLength)
                : Woff2Decoder.Decode(data, maxLength, brotli ?? BrotliDecompressor.TryDecompress);
        }
        catch (WebFontException exception)
        {
            return exception.Fault;
        }
    }
}
