using System.Text;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// Reads the characters a token's value has (CSS Syntax 3, sections 3.3 and 4.3.7): an escape is the character it names, and a null
/// character, half a surrogate pair and an escape that names none are U+FFFD.
/// </summary>
internal ref struct CssTextDecoder
{
    private readonly ReadOnlySpan<char> _text;
    private readonly bool _isString;
    private int _position;

    /// <summary>Starts to read a value.</summary>
    /// <param name="text">The value as written, without its quotes.</param>
    /// <param name="isString">Whether it is quoted: a backslash at its end is then nothing, rather than U+FFFD.</param>
    internal CssTextDecoder(ReadOnlySpan<char> text, bool isString)
    {
        _text = text;
        _isString = isString;
        _position = 0;
    }

    /// <summary>Reads the next character.</summary>
    /// <param name="rune">The character.</param>
    /// <returns>Whether there was one.</returns>
    internal bool TryRead(out Rune rune)
    {
        while (_position < _text.Length)
        {
            if (_text[_position] != '\\')
            {
                rune = ReadRaw();
                return true;
            }

            _position++;

            if (_position >= _text.Length)
            {
                if (_isString)
                {
                    break;
                }

                rune = Rune.ReplacementChar;
                return true;
            }

            if (char.IsAsciiHexDigit(_text[_position]))
            {
                rune = ReadCode();
                return true;
            }

            if (!CssCharacters.IsNewLine(_text[_position]))
            {
                rune = ReadRaw();
                return true;
            }

            // A line continued: only a string has one.
            PassWhiteSpace();
        }

        rune = default;
        return false;
    }

    /// <summary>Reads what remains, and gives whether it is a text, the case of ASCII letters aside.</summary>
    /// <param name="lowercase">The text, in lowercase ASCII.</param>
    /// <returns>Whether it is.</returns>
    internal bool ReadsAsKeyword(ReadOnlySpan<char> lowercase)
    {
        foreach (var expected in lowercase)
        {
            if (!TryRead(out var rune) || !rune.IsAscii || char.ToLowerInvariant((char)rune.Value) != expected)
            {
                return false;
            }
        }

        return !TryRead(out _);
    }

    /// <summary>Reads what remains, and gives whether it is a text, case included.</summary>
    /// <param name="text">The text, with no half of a surrogate pair.</param>
    /// <returns>Whether it is.</returns>
    internal bool ReadsAs(ReadOnlySpan<char> text)
    {
        while (TryRead(out var rune))
        {
            if (Rune.DecodeFromUtf16(text, out var expected, out var length) != System.Buffers.OperationStatus.Done || rune != expected)
            {
                return false;
            }

            text = text[length..];
        }

        return text.IsEmpty;
    }

    /// <summary>Writes what remains, never longer than it is written.</summary>
    /// <param name="destination">Where it is written.</param>
    /// <returns>How many characters were.</returns>
    internal int CopyTo(Span<char> destination)
    {
        var length = 0;

        while (TryRead(out var rune))
        {
            length += rune.EncodeToUtf16(destination[length..]);
        }

        return length;
    }

    private Rune ReadRaw()
    {
        var status = Rune.DecodeFromUtf16(_text[_position..], out var rune, out var length);
        _position += length;

        return status != System.Buffers.OperationStatus.Done || rune.Value == 0 ? Rune.ReplacementChar : rune;
    }

    private Rune ReadCode()
    {
        var code = 0;

        for (var digits = 0; digits < 6 && _position < _text.Length && char.IsAsciiHexDigit(_text[_position]); digits++)
        {
            code = (code << 4) | CssCharacters.HexadecimalValue(_text[_position++]);
        }

        if (_position < _text.Length && CssCharacters.IsWhiteSpace(_text[_position]))
        {
            PassWhiteSpace();
        }

        return code != 0 && Rune.TryCreate(code, out var rune) ? rune : Rune.ReplacementChar;
    }

    /// <summary>Passes one character of white space, a carriage return and the line feed after it being one.</summary>
    private void PassWhiteSpace() => _position += _text[_position..].StartsWith("\r\n") ? 2 : 1;
}
