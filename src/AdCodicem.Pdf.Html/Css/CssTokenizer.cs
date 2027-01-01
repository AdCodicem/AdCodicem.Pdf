using System.Buffers;
using System.Globalization;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// Reads the tokens of a stylesheet one after the other, as CSS Syntax 3 says (section 4), without allocating: any text has tokens, and
/// each but the last has one character or more, so that reading ends.
/// </summary>
/// <remarks>Comments are passed over, as the specification asks: white space on both sides of one is two tokens.</remarks>
internal ref struct CssTokenizer
{
    /// <summary>What a string's characters are searched for: its end, an escape, and what is read as U+FFFD or may be.</summary>
    private static readonly SearchValues<char> StringStops = SearchValues.Create(
        ['"', '\'', '\\', '\n', '\r', '\f', '\0', .. Enumerable.Range(0xD800, 0x800).Select(code => (char)code)]);

    private readonly ReadOnlySpan<char> _text;
    private readonly int _end;
    private readonly bool _readsUnicodeRanges;
    private int _position;

    /// <summary>Starts to read a text.</summary>
    /// <param name="text">The text.</param>
    internal CssTokenizer(ReadOnlySpan<char> text)
        : this(text, 0, text.Length, readsUnicodeRanges: false)
    {
    }

    /// <summary>Starts to read a part of a text, as if the text ended where the part does.</summary>
    /// <param name="text">The text, which the offsets of the tokens are in.</param>
    /// <param name="start">The first character read.</param>
    /// <param name="end">Past the last character read.</param>
    /// <param name="readsUnicodeRanges">Whether <c>U+26</c> is a range of characters, as in the value of a <c>unicode-range</c> descriptor.</param>
    internal CssTokenizer(ReadOnlySpan<char> text, int start, int end, bool readsUnicodeRanges)
    {
        _text = text[..end];
        _position = start;
        _end = end;
        _readsUnicodeRanges = readsUnicodeRanges;
    }

    /// <summary>Reads the next token (section 4.3.1).</summary>
    /// <returns>The token, <see cref="CssTokenKind.EndOfText"/> at the end and after it.</returns>
    internal CssToken Read()
    {
        PassComments();

        if (_position >= _end)
        {
            return CssToken.Simple(CssTokenKind.EndOfText, _end, _end);
        }

        var start = _position;
        var character = _text[start];

        switch (character)
        {
            case ' ' or '\t' or '\n' or '\r' or '\f':
                PassWhiteSpace();
                return CssToken.Simple(CssTokenKind.WhiteSpace, start, _position);
            case '"' or '\'':
                return ReadString(character);
            case '#':
                return ReadHash();
            case '(':
                return ReadCharacter(CssTokenKind.OpenParenthesis);
            case ')':
                return ReadCharacter(CssTokenKind.CloseParenthesis);
            case ',':
                return ReadCharacter(CssTokenKind.Comma);
            case ':':
                return ReadCharacter(CssTokenKind.Colon);
            case ';':
                return ReadCharacter(CssTokenKind.Semicolon);
            case '[':
                return ReadCharacter(CssTokenKind.OpenBracket);
            case ']':
                return ReadCharacter(CssTokenKind.CloseBracket);
            case '{':
                return ReadCharacter(CssTokenKind.OpenBrace);
            case '}':
                return ReadCharacter(CssTokenKind.CloseBrace);
            case '+' or '.' when StartsNumber(start):
            case >= '0' and <= '9':
                return ReadNumeric();
            case '-' when StartsNumber(start):
                return ReadNumeric();
            case '-' when _text[start..].StartsWith("-->"):
                _position += 3;
                return CssToken.Simple(CssTokenKind.Cdc, start, _position);
            case '<' when _text[start..].StartsWith("<!--"):
                _position += 4;
                return CssToken.Simple(CssTokenKind.Cdo, start, _position);
            case '@' when StartsName(start + 1):
                _position++;
                return CssToken.Named(CssTokenKind.AtKeyword, PassName(), start, _position, start + 1);
            case 'u' or 'U' when _readsUnicodeRanges && StartsUnicodeRange(start):
                return ReadUnicodeRange();
            default:
                if (StartsName(start))
                {
                    return ReadNamed();
                }

                _position++;
                return CssToken.Delimiter(start, character);
        }
    }

    private CssToken ReadCharacter(CssTokenKind kind) => CssToken.Simple(kind, _position, ++_position);

    /// <summary>Passes over comments, one that nothing closes running to the end (section 4.3.2).</summary>
    private void PassComments()
    {
        while (_position + 1 < _end && _text[_position] == '/' && _text[_position + 1] == '*')
        {
            var length = _text[(_position + 2)..].IndexOf("*/");
            _position = length < 0 ? _end : _position + 2 + length + 2;
        }
    }

    private void PassWhiteSpace()
    {
        while (_position < _end && CssCharacters.IsWhiteSpace(_text[_position]))
        {
            _position++;
        }
    }

    private CssToken ReadHash()
    {
        var start = _position++;

        if (!(_position < _end && CssCharacters.IsName(_text[_position])) && !IsEscape(_position))
        {
            return CssToken.Delimiter(start, '#');
        }

        var id = StartsName(_position) ? CssTokenFlags.Id : CssTokenFlags.None;

        return CssToken.Named(CssTokenKind.Hash, id | PassName(), start, _position, start + 1);
    }

    /// <summary>Reads a string (section 4.3.5); one that a line break ends leaves that line break to the next token.</summary>
    private CssToken ReadString(char quote)
    {
        var start = _position++;
        var flags = CssTokenFlags.None;

        while (true)
        {
            var length = _text[_position..].IndexOfAny(StringStops);
            _position = length < 0 ? _end : _position + length;

            if (_position >= _end)
            {
                return CssToken.Named(CssTokenKind.String, flags | CssTokenFlags.Unterminated, start, _end, start + 1);
            }

            var character = _text[_position];

            if (character == quote)
            {
                _position++;
                return CssToken.Named(CssTokenKind.String, flags, start, _position, start + 1);
            }

            if (CssCharacters.IsNewLine(character))
            {
                return CssToken.Simple(CssTokenKind.BadString, start, _position);
            }

            if (character == '\\')
            {
                // A backslash before a line break joins the two lines; before the end of the text it is nothing.
                flags |= CssTokenFlags.Encoded;
                _position++;

                if (_position < _end && CssCharacters.IsNewLine(_text[_position]))
                {
                    PassNewLine();
                }
                else
                {
                    PassEscape();
                }
            }
            else
            {
                flags |= PassCharacter();
            }
        }
    }

    /// <summary>Reads a name, a function or an address without quotes (section 4.3.4).</summary>
    private CssToken ReadNamed()
    {
        var start = _position;
        var flags = PassName();

        if (_position >= _end || _text[_position] != '(')
        {
            return CssToken.Named(CssTokenKind.Ident, flags, start, _position, start);
        }

        var isUrl = new CssTextDecoder(_text[start.._position], isString: false).ReadsAsKeyword("url");
        _position++;

        if (isUrl)
        {
            var next = _position;

            while (next < _end && CssCharacters.IsWhiteSpace(_text[next]))
            {
                next++;
            }

            if (next >= _end || _text[next] is not ('"' or '\''))
            {
                return ReadUrl(start, next);
            }
        }

        return CssToken.Named(CssTokenKind.Function, flags, start, _position, start);
    }

    /// <summary>Reads an address without quotes from its first character (section 4.3.6).</summary>
    private CssToken ReadUrl(int start, int valueStart)
    {
        var flags = CssTokenFlags.None;
        _position = valueStart;

        while (_position < _end)
        {
            var character = _text[_position];

            if (character == ')')
            {
                _position++;
                return CssToken.Url(flags, start, _position, valueStart, _position - 1);
            }

            if (CssCharacters.IsWhiteSpace(character))
            {
                var valueEnd = _position;
                PassWhiteSpace();

                if (_position >= _end)
                {
                    return CssToken.Url(flags | CssTokenFlags.Unterminated, start, _end, valueStart, valueEnd);
                }

                if (_text[_position] != ')')
                {
                    return ReadBadUrl(start);
                }

                _position++;
                return CssToken.Url(flags, start, _position, valueStart, valueEnd);
            }

            if (character == '\\' && IsEscape(_position))
            {
                flags |= CssTokenFlags.Encoded;
                _position++;
                PassEscape();
            }
            else if (character is '"' or '\'' or '(' or '\\' || CssCharacters.IsNonPrintable(character))
            {
                return ReadBadUrl(start);
            }
            else
            {
                flags |= PassCharacter();
            }
        }

        return CssToken.Url(flags | CssTokenFlags.Unterminated, start, _end, valueStart, _end);
    }

    /// <summary>Passes what remains of an address that is none, to the parenthesis that closes it (section 4.3.15).</summary>
    private CssToken ReadBadUrl(int start)
    {
        while (_position < _end)
        {
            var character = _text[_position++];

            if (character == ')')
            {
                break;
            }

            if (character == '\\' && IsEscape(_position - 1))
            {
                PassEscape();
            }
        }

        return CssToken.Simple(CssTokenKind.BadUrl, start, _position);
    }

    /// <summary>Reads a number, and the unit or the percent sign after it (sections 4.3.3 and 4.3.13).</summary>
    private CssToken ReadNumeric()
    {
        var start = _position;
        var flags = CssTokenFlags.Integer;

        if (_text[_position] is '+' or '-')
        {
            _position++;
        }

        PassDigits();

        if (IsAt(_position, '.') && IsDigitAt(_position + 1))
        {
            flags = CssTokenFlags.None;
            _position++;
            PassDigits();
        }

        if (IsAt(_position, 'e') || IsAt(_position, 'E'))
        {
            var exponent = IsAt(_position + 1, '+') || IsAt(_position + 1, '-') ? _position + 2 : _position + 1;

            if (IsDigitAt(exponent))
            {
                flags = CssTokenFlags.None;
                _position = exponent;
                PassDigits();
            }
        }

        var end = _position;
        var number = ParseNumber(_text[start..end]);

        if (StartsName(end))
        {
            flags |= PassName();
            return CssToken.Numeric(CssTokenKind.Dimension, flags, start, _position, end, number);
        }

        if (IsAt(end, '%'))
        {
            _position++;
            return CssToken.Numeric(CssTokenKind.Percentage, flags, start, _position, end, number);
        }

        return CssToken.Numeric(CssTokenKind.Number, flags, start, end, end, number);
    }

    /// <summary>Reads <c>U+26</c>, <c>U+4??</c> or <c>U+0-7F</c> (section 4.3.14).</summary>
    private CssToken ReadUnicodeRange()
    {
        var start = _position;
        _position += 2;
        var (first, digits) = ReadHexadecimal(6);
        var last = first;

        while (digits < 6 && IsAt(_position, '?'))
        {
            _position++;
            digits++;
            first <<= 4;
            last = (last << 4) | 0xF;
        }

        // An end is read only where no question mark was.
        if (_text[_position - 1] != '?' && IsAt(_position, '-') && _position + 1 < _end && char.IsAsciiHexDigit(_text[_position + 1]))
        {
            _position++;
            (last, _) = ReadHexadecimal(6);
        }

        return CssToken.Range(start, _position, first, last);
    }

    private (int Value, int Digits) ReadHexadecimal(int most)
    {
        var value = 0;
        var digits = 0;

        while (digits < most && _position < _end && char.IsAsciiHexDigit(_text[_position]))
        {
            value = (value << 4) | CssCharacters.HexadecimalValue(_text[_position]);
            _position++;
            digits++;
        }

        return (value, digits);
    }

    /// <summary>Passes the characters of a name (section 4.3.12).</summary>
    /// <returns><see cref="CssTokenFlags.Encoded"/> where the name is not its characters as written.</returns>
    private CssTokenFlags PassName()
    {
        var flags = CssTokenFlags.None;

        while (true)
        {
            _position += CssCharacters.AsciiNameLength(_text[_position..]);

            if (_position >= _end)
            {
                return flags;
            }

            if (IsEscape(_position))
            {
                flags |= CssTokenFlags.Encoded;
                _position++;
                PassEscape();
            }
            else if (CssCharacters.IsName(_text[_position]))
            {
                flags |= PassCharacter();
            }
            else
            {
                return flags;
            }
        }
    }

    /// <summary>Passes one character, two for a surrogate pair.</summary>
    /// <returns><see cref="CssTokenFlags.Encoded"/> for a character read as U+FFFD: a null one, or half a surrogate pair.</returns>
    private CssTokenFlags PassCharacter()
    {
        var character = _text[_position++];

        if (!char.IsSurrogate(character))
        {
            return character == '\0' ? CssTokenFlags.Encoded : CssTokenFlags.None;
        }

        if (char.IsHighSurrogate(character) && _position < _end && char.IsLowSurrogate(_text[_position]))
        {
            _position++;
            return CssTokenFlags.None;
        }

        return CssTokenFlags.Encoded;
    }

    /// <summary>Passes what an escape has after its backslash (section 4.3.7), which may be the end of the text.</summary>
    private void PassEscape()
    {
        if (_position >= _end)
        {
            return;
        }

        if (!char.IsAsciiHexDigit(_text[_position]))
        {
            PassCharacter();
            return;
        }

        for (var digits = 0; digits < 6 && _position < _end && char.IsAsciiHexDigit(_text[_position]); digits++)
        {
            _position++;
        }

        if (_position < _end && CssCharacters.IsWhiteSpace(_text[_position]))
        {
            PassNewLine();
        }
    }

    /// <summary>Passes one character of white space, a carriage return and the line feed after it being one.</summary>
    private void PassNewLine() => _position += _text[_position] == '\r' && IsAt(_position + 1, '\n') ? 2 : 1;

    private void PassDigits()
    {
        while (IsDigitAt(_position))
        {
            _position++;
        }
    }

    private readonly bool IsAt(int position, char character) => position < _end && _text[position] == character;

    private readonly bool IsDigitAt(int position) => position < _end && char.IsAsciiDigit(_text[position]);

    /// <summary>Gives whether an escape starts at a position (section 4.3.8): the end of the text may follow its backslash.</summary>
    private readonly bool IsEscape(int position) =>
        IsAt(position, '\\') && (position + 1 >= _end || !CssCharacters.IsNewLine(_text[position + 1]));

    /// <summary>Gives whether a name starts at a position (section 4.3.9).</summary>
    private readonly bool StartsName(int position)
    {
        if (!IsAt(position, '-'))
        {
            return position < _end && (CssCharacters.IsNameStart(_text[position]) || IsEscape(position));
        }

        var next = position + 1;

        return next < _end && (_text[next] == '-' || CssCharacters.IsNameStart(_text[next]) || IsEscape(next));
    }

    /// <summary>Gives whether a number starts at a position that has a sign or a point (section 4.3.10).</summary>
    private readonly bool StartsNumber(int position)
    {
        var next = _text[position] == '.' ? position : position + 1;

        return IsDigitAt(next) || (IsAt(next, '.') && IsDigitAt(next + 1));
    }

    private readonly bool StartsUnicodeRange(int position) =>
        IsAt(position + 1, '+') && position + 2 < _end && (_text[position + 2] == '?' || char.IsAsciiHexDigit(_text[position + 2]));

    /// <summary>
    /// Gives the nearest <see cref="double"/> of a number, the greatest one in its place: a length no page could hold is then clamped as
    /// Values 4 asks (section 10.12), and no infinity enters a sum.
    /// </summary>
    private static double ParseNumber(ReadOnlySpan<char> text)
    {
        // Most numbers are a few digits, which need no general parser: an integer under 2^53 over a power of ten a double holds exactly is
        // rounded once, as the parser rounds.
        var digits = 0L;
        var decimals = -1;

        if (text.Length <= 15)
        {
            foreach (var character in text[(text[0] is '+' or '-' ? 1 : 0)..])
            {
                if (char.IsAsciiDigit(character))
                {
                    digits = (digits * 10) + (character - '0');
                    decimals += decimals >= 0 ? 1 : 0;
                }
                else if (character == '.')
                {
                    decimals = 0;
                }
                else
                {
                    return ParseAnyNumber(text);
                }
            }

            var number = decimals <= 0 ? digits : digits / PowersOfTen[decimals];

            return text[0] == '-' ? -number : number;
        }

        return ParseAnyNumber(text);
    }

    private static double ParseAnyNumber(ReadOnlySpan<char> text) =>
        Math.Clamp(double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture), double.MinValue, double.MaxValue);

    private static ReadOnlySpan<double> PowersOfTen => [1, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15];
}
