using System.Buffers;
using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>The content of a specification as it is written, some of its characters escaped as bytes of UTF-8.</summary>
/// <param name="written">The value of <c>data</c>.</param>
internal readonly ref struct EscapedContent(ReadOnlySpan<char> written)
{
    /// <summary>How many characters an escape is written in: the most a byte of the content takes.</summary>
    public const int Escape = 3;

    private readonly ReadOnlySpan<char> _written = written;

    /// <summary>Decodes the character at a place, and moves the place past it.</summary>
    /// <param name="place">The place, before the end.</param>
    /// <param name="character">The character.</param>
    /// <returns>What is wrong there, or null.</returns>
    public string? Read(ref int place, out Rune character)
    {
        var rest = _written[place..];

        if (rest[0] != '%')
        {
            var status = Rune.DecodeFromUtf16(rest, out character, out var read);

            if (status != OperationStatus.Done)
            {
                return "This is half a surrogate pair, which is no character.";
            }

            place += read;
            return null;
        }

        Span<byte> bytes = stackalloc byte[4];
        var count = 0;

        while (count < bytes.Length && ByteAt(rest, Escape * count) is { } value)
        {
            bytes[count++] = value;
        }

        if (count == 0)
        {
            character = default;
            return "Two hexadecimal digits follow a percent sign. One that belongs to the content is written %25.";
        }

        if (Rune.DecodeFromUtf8(bytes[..count], out character, out var consumed) != OperationStatus.Done)
        {
            return "The bytes escaped here are no character in UTF-8.";
        }

        place += Escape * consumed;
        return null;
    }

    /// <summary>Gives the place, as it is written, of a character of the content, which <see cref="Read"/> has decoded.</summary>
    /// <param name="index">Its place among the characters decoded, in UTF-16.</param>
    public int PlaceOf(int index)
    {
        var place = 0;

        for (var decoded = 0; decoded < index && place < _written.Length;)
        {
            _ = Read(ref place, out var character);
            decoded += character.Utf16SequenceLength;
        }

        return place;
    }

    private static byte? ByteAt(ReadOnlySpan<char> text, int place) =>
        place + Escape <= text.Length && text[place] == '%' && char.IsAsciiHexDigit(text[place + 1]) && char.IsAsciiHexDigit(text[place + 2])
            ? byte.Parse(text.Slice(place + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)
            : null;
}
