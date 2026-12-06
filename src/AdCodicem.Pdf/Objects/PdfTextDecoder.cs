using System.Buffers.Binary;
using System.Text;

namespace AdCodicem.Pdf.Objects;

/// <summary>
/// Reads a text string's bytes as characters, one scalar value at a time, allocating nothing: the form
/// <see cref="PdfString.ToText"/> documents, told by the bytes that start the string.
/// </summary>
/// <remarks>
/// A language escape — U+001B, a two-byte language code, an optional two-byte country code, U+001B (ISO 32000-2
/// 7.9.2.2.2) — is removed from UTF-16 and UTF-8 text where one to <see cref="MaxEscapeContent"/> code units lie between
/// its two U+001B: the code's bytes packed two to a UTF-16 unit, as the standard writes them, or a character a unit, as
/// some producers do. The search for the closing U+001B so looks a few units ahead, never further, and a U+001B no other
/// follows that closely is text.
/// </remarks>
internal ref struct PdfTextDecoder
{
    private const byte Escape = 0x1B;

    /// <summary>
    /// The most code units a language escape holds between its two U+001B: a language code and a country code, two bytes
    /// each, a character a unit.
    /// </summary>
    private const int MaxEscapeContent = 4;

    private readonly ReadOnlySpan<byte> _text;
    private readonly PdfTextForm _form;
    private int _position;

    /// <summary>Starts reading <paramref name="bytes"/>, a string's whole content, past its byte order mark if any.</summary>
    public PdfTextDecoder(ReadOnlySpan<byte> bytes)
    {
        _form = FormOf(bytes, out var mark);
        _text = bytes[mark..];
    }

    /// <summary>Says which encoding <paramref name="bytes"/> are in, and how many bytes its mark takes.</summary>
    public static PdfTextForm FormOf(ReadOnlySpan<byte> bytes, out int mark)
    {
        if (bytes is [0xFE, 0xFF, ..])
        {
            mark = 2;
            return PdfTextForm.Utf16BigEndian;
        }

        if (bytes is [0xFF, 0xFE, ..])
        {
            mark = 2;
            return PdfTextForm.Utf16LittleEndian;
        }

        if (bytes is [0xEF, 0xBB, 0xBF, ..])
        {
            mark = 3;
            return PdfTextForm.Utf8;
        }

        mark = 0;
        return PdfTextForm.PdfDocEncoding;
    }

    /// <summary>
    /// Reads the next character, or false at the end of the text. A sequence no encoding holds — a dangling last byte of
    /// UTF-16, half of a surrogate pair alone, an invalid or cut UTF-8 sequence — reads as U+FFFD, the replacement
    /// character, one per maximal ill-formed part, as Unicode recommends (Unicode 15, 3.9).
    /// </summary>
    public bool TryRead(out Rune rune)
    {
        while (_position < _text.Length)
        {
            if (_form == PdfTextForm.PdfDocEncoding)
            {
                rune = new Rune(PdfDocEncoding.Decode(_text[_position++]));
                return true;
            }

            rune = _form == PdfTextForm.Utf8 ? ReadUtf8() : ReadUtf16();

            if (rune.Value != Escape || !SkipEscape())
            {
                return true;
            }

            // A whole escape was skipped: what follows it is read next.
        }

        rune = default;
        return false;
    }

    private Rune ReadUtf8()
    {
        _ = Rune.DecodeFromUtf8(_text[_position..], out var rune, out var consumed);
        _position += consumed;
        return rune;
    }

    private Rune ReadUtf16()
    {
        if (_text.Length - _position < 2)
        {
            _position = _text.Length;
            return Rune.ReplacementChar;
        }

        var unit = Unit(_position);
        _position += 2;

        if (!char.IsSurrogate(unit))
        {
            return new Rune(unit);
        }

        if (char.IsHighSurrogate(unit) && _text.Length - _position >= 2 && char.IsLowSurrogate(Unit(_position)))
        {
            var low = Unit(_position);
            _position += 2;
            return new Rune(unit, low);
        }

        return Rune.ReplacementChar;
    }

    private readonly char Unit(int at) => (char)(_form == PdfTextForm.Utf16BigEndian
        ? BinaryPrimitives.ReadUInt16BigEndian(_text[at..])
        : BinaryPrimitives.ReadUInt16LittleEndian(_text[at..]));

    /// <summary>
    /// Moves past the U+001B that closes the escape the one just read opens, one to <see cref="MaxEscapeContent"/> code
    /// units further on, or returns false, moving nowhere, when none does: the U+001B is then text.
    /// </summary>
    private bool SkipEscape()
    {
        // A byte 0x1B is never part of a longer UTF-8 sequence, so in UTF-8 a byte 1B ahead is a U+001B.
        var unit = _form == PdfTextForm.Utf8 ? 1 : 2;

        for (var content = 0; content <= MaxEscapeContent && _text.Length - _position - (content * unit) >= unit; content++)
        {
            var at = _position + (content * unit);
            if (unit == 1 ? _text[at] == Escape : Unit(at) == (char)Escape)
            {
                if (content == 0)
                {
                    return false;
                }

                _position = at + unit;
                return true;
            }
        }

        return false;
    }
}
