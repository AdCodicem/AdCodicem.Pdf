namespace AdCodicem.Pdf.IO.Filters;

/// <summary>
/// The Adler-32 checksum that ends a zlib stream (RFC 1950, section 8.2), computed over what the stream decodes to.
/// </summary>
/// <remarks>
/// Two sums modulo 65,521, the largest prime below 2<sup>16</sup>: the first of the bytes plus one, the second of the
/// first's successive values. The sums are reduced once every <see cref="BlockLength"/> bytes, the most for which the
/// second cannot overflow 32 bits, so a byte costs two additions. Nothing is allocated: a caller passes the value
/// back to go on over the next piece of the data.
/// </remarks>
internal static class Adler32
{
    /// <summary>The checksum of no data, from which every computation starts.</summary>
    public const uint Initial = 1;

    /// <summary>The modulus of both sums.</summary>
    internal const uint Modulus = 65521;

    /// <summary>
    /// The most bytes summed between two reductions: the largest n for which 255 n (n + 1) / 2 + (n + 1) (65,521 - 1)
    /// stays below 2<sup>32</sup>, as zlib's <c>NMAX</c>.
    /// </summary>
    private const int BlockLength = 5552;

    /// <summary>Goes on computing the checksum <paramref name="adler"/> over <paramref name="data"/>.</summary>
    /// <param name="adler">The checksum of the data before <paramref name="data"/>: <see cref="Initial"/> for none.</param>
    /// <param name="data">The next bytes.</param>
    /// <returns>The checksum of the data before and <paramref name="data"/>.</returns>
    public static uint Update(uint adler, ReadOnlySpan<byte> data)
    {
        var a = adler & 0xFFFF;
        var b = adler >> 16;

        while (!data.IsEmpty)
        {
            var block = data[..Math.Min(data.Length, BlockLength)];

            foreach (var value in block)
            {
                a += value;
                b += a;
            }

            a %= Modulus;
            b %= Modulus;
            data = data[block.Length..];
        }

        return (b << 16) | a;
    }
}
