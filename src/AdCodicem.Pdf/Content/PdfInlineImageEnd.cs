using System.Buffers.Binary;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;

namespace AdCodicem.Pdf.Content;

/// <summary>Tells whether the data of an inline image says itself that it ends where its end was guessed to be: what its first filter reads ends there, but for white space.</summary>
/// <remarks>
/// <para>
/// What the data decodes to is never made: Flate data is read a code at a time, a JPEG by its markers, run lengths by their lengths, and the others by what ends them, which nothing before it can hold.
/// </para>
/// <para>
/// It reads the data once, up to where its end was guessed to be, so that a content is read once more at most. An LZW image is never known to end: its codes are of as many bits as its parameters say.
/// </para>
/// </remarks>
internal sealed class PdfInlineImageEnd
{
    /// <summary>How many bytes of data there are for each block of Flate data but the first.</summary>
    /// <remarks>
    /// No bound (ADR 34): an image of shorter blocks is left as one whose end is a guess. A block may have codes of its own, whose tables take the time some hundred bytes do, in ten bytes.
    /// </remarks>
    private const int MinBlockLength = 64;

    /// <summary>The fewest zeros that start the code which ends a line of a fax, and that no other code of one has.</summary>
    private const int EndOfLineZeros = 11;

    private DeflateReader? _deflate;

    /// <summary>Tells whether <paramref name="data"/>, all there is between the image's <c>ID</c> and the <c>EI</c> found, ends there by what it says.</summary>
    /// <param name="data">The data.</param>
    /// <param name="encoding">What its first filter is.</param>
    /// <param name="isStartSure">Whether it starts where <paramref name="data"/> does, rather than at the line feed before.</param>
    public bool IsSure(ReadOnlySpan<byte> data, PdfInlineImageShape.Encoding encoding, bool isStartSure)
    {
        var end = encoding switch
        {
            PdfInlineImageShape.Encoding.Hexadecimal => data.IndexOf((byte)'>') + 1,
            PdfInlineImageShape.Encoding.Base85 => EndOfBase85(data),
            PdfInlineImageShape.Encoding.Flate => EndOfFlate(data),
            PdfInlineImageShape.Encoding.Jpeg => EndOfJpeg(data),
            PdfInlineImageShape.Encoding.RunLength => isStartSure ? EndOfRuns(data) : 0,
            PdfInlineImageShape.Encoding.Fax => EndOfFax(data),
            _ => 0,
        };

        return end > 0 && IsSpace(data[end..]);
    }

    private static bool IsSpace(ReadOnlySpan<byte> data)
    {
        foreach (var value in data)
        {
            if (!PdfCharacters.IsWhitespace(value))
            {
                return false;
            }
        }

        return true;
    }

    // Each gives where the data ends, or 0 where it does not say.

    private static int EndOfBase85(ReadOnlySpan<byte> data)
    {
        var at = data.IndexOf((byte)'~') + 1;

        while (at > 0 && at < data.Length && PdfCharacters.IsWhitespace(data[at]))
        {
            at++;
        }

        return at > 0 && at < data.Length && data[at] == (byte)'>' ? at + 1 : 0;
    }

    private int EndOfFlate(ReadOnlySpan<byte> data)
    {
        // The zlib header: deflate, no preset dictionary, and a sum of its own.
        if (data.Length < 2 || (data[0] & 0x0F) != 8 || (data[1] & 0x20) != 0 || BinaryPrimitives.ReadUInt16BigEndian(data) % 31 != 0)
        {
            return 0;
        }

        var deflate = _deflate ??= new DeflateReader();
        var read = new DeflateData(data);
        var position = new DeflatePosition(16);
        var blocks = 1 + (data.Length / MinBlockLength);

        while (!position.Ended)
        {
            if (!position.InBlock && blocks-- == 0)
            {
                return 0;
            }

            if (deflate.Read(read, ref position, out _, out _) == DeflateElement.Fault)
            {
                return 0;
            }
        }

        // The checksum of what the data decodes to follows, from a whole byte.
        var end = ((position.Bit + 7) / 8) + sizeof(uint);
        return end <= data.Length ? (int)end : 0;
    }

    private static int EndOfJpeg(ReadOnlySpan<byte> data)
    {
        const byte Prefix = 0xFF;
        const byte StartOfImage = 0xD8;
        const byte EndOfImage = 0xD9;
        const byte StartOfScan = 0xDA;

        if (!data.StartsWith([Prefix, StartOfImage]))
        {
            return 0;
        }

        var at = 2;
        var isInScan = false;

        while (true)
        {
            var next = data[at..].IndexOf(Prefix);

            if (next < 0 || (next > 0 && !isInScan))
            {
                return 0;
            }

            at += next;

            // Any number of them may come before a marker.
            while (at < data.Length && data[at] == Prefix)
            {
                at++;
            }

            if (at >= data.Length)
            {
                return 0;
            }

            var marker = data[at++];

            if (marker == EndOfImage)
            {
                return at;
            }

            if (isInScan && marker is 0 or (>= 0xD0 and <= 0xD7))
            {
                continue;
            }

            if (data.Length - at < 2 || BinaryPrimitives.ReadUInt16BigEndian(data[at..]) is var length && (length < 2 || length > data.Length - at))
            {
                return 0;
            }

            at += length;
            isInScan = marker == StartOfScan;
        }
    }

    private static int EndOfRuns(ReadOnlySpan<byte> data)
    {
        const byte EndOfData = 128;
        var at = 0;

        while (at < data.Length)
        {
            var length = data[at++];

            if (length == EndOfData)
            {
                return at;
            }

            at += length < EndOfData ? length + 1 : 1;
        }

        return 0;
    }

    /// <summary>Looks for two codes that end a line in a row, with nothing between them but the bit that may tell how the next is written: a fax has them at its end alone, twice or six times.</summary>
    private static int EndOfFax(ReadOnlySpan<byte> data)
    {
        // Found once: what ends a line may itself be white space, as many times as the data is long.
        var space = data.Length;

        while (space > 0 && PdfCharacters.IsWhitespace(data[space - 1]))
        {
            space--;
        }

        var zeros = 0;
        var lines = 0;
        var isTagged = false;

        for (var bit = 0L; bit < data.Length * 8L; bit++)
        {
            if ((data[(int)(bit >> 3)] & (0x80 >> (int)(bit & 7))) == 0)
            {
                zeros++;
                continue;
            }

            if (zeros >= EndOfLineZeros)
            {
                (lines, isTagged) = (lines + 1, false);
            }
            else if (zeros == 0 && lines > 0 && !isTagged)
            {
                // The bit after the code, which may tell how a line is written, is one in the codes at the end.
                isTagged = true;
            }
            else if (lines >= 2)
            {
                return 0;
            }
            else
            {
                lines = 0;
            }

            zeros = 0;
            var end = (int)(bit >> 3) + 1;

            if (lines >= 2 && (byte)(data[end - 1] << (int)((bit & 7) + 1)) == 0 && end >= space)
            {
                return end;
            }
        }

        return 0;
    }
}
