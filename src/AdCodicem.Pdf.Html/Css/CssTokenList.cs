using System.Buffers;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// The tokens of a text, in order, each that opens a block or a function with the index of what closes it, so that a component value is
/// passed over in one step and no reader needs to recurse: nesting costs no stack, however deep (CSS Syntax 3, sections 5.5.8 to 5.5.10).
/// </summary>
/// <remarks>The array is rented, and the text let go of with it: dispose the list once what it was read for is built.</remarks>
internal sealed class CssTokenList : IDisposable
{
    /// <summary>The least the array has, where the text has as many characters; it doubles from there, and a token has a character or more.</summary>
    private const int InitialCapacity = 256;

    /// <summary>The most characters a name that CSS itself has: none is as long.</summary>
    internal const int NameLength = 64;

    private string _text;
    private CssToken[] _tokens;

    private CssTokenList(string text)
    {
        _text = text;
        _tokens = ArrayPool<CssToken>.Shared.Rent(Math.Max(Math.Clamp(text.Length, 1, InitialCapacity), Math.Min(text.Length / 4, 16_384)));
    }

    /// <summary>Gets the text the tokens are in.</summary>
    internal string Text => _text;

    /// <summary>Gets how many tokens there are, those of <see cref="AddUnicodeRanges"/> included.</summary>
    internal int Count { get; private set; }

    /// <summary>Gets a token.</summary>
    /// <param name="index">Its index.</param>
    /// <returns>The token.</returns>
    internal ref readonly CssToken this[int index] => ref _tokens.AsSpan(0, Count)[index];

    /// <summary>Reads the tokens of a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>Its tokens.</returns>
    internal static CssTokenList Read(string text)
    {
        var tokens = new CssTokenList(text);
        tokens.Add(new CssTokenizer(text));

        return tokens;
    }

    /// <summary>Gives the index past a component value: past what closes it where the token opens one.</summary>
    /// <param name="index">The index of its first token.</param>
    /// <param name="end">The end of the tokens it is among.</param>
    /// <returns>The index.</returns>
    internal int After(int index, int end)
    {
        ref readonly var token = ref this[index];

        return !token.IsOpening ? index + 1 : token.Match < end ? token.Match + 1 : end;
    }

    /// <summary>
    /// Reads a part of the text again, its <c>U+26</c> as ranges of characters (section 5.5.11), after the tokens there are.
    /// </summary>
    /// <param name="start">The part's first character.</param>
    /// <param name="end">Past the part's last character.</param>
    /// <returns>The index of the first of its tokens, the last being the list's.</returns>
    internal int AddUnicodeRanges(int start, int end)
    {
        var first = Count;
        Add(new CssTokenizer(_text, start, end, readsUnicodeRanges: true));

        return first;
    }

    /// <summary>Gives whether a number, a percentage or a dimension is written with its sign.</summary>
    /// <param name="token">The token.</param>
    /// <returns>Whether it is.</returns>
    internal bool HasSign(in CssToken token) => _text[token.Start] is '+' or '-';

    /// <summary>Gives the value of a token as it is written, escapes included.</summary>
    /// <param name="token">The token.</param>
    /// <returns>Its characters.</returns>
    internal ReadOnlySpan<char> RawValueOf(in CssToken token) => _text.AsSpan(token.ValueStart, token.ValueEnd - token.ValueStart);

    /// <summary>Gives the value of a token: a name without its at sign, a string without its quotes, a dimension's unit.</summary>
    /// <param name="token">The token.</param>
    /// <returns>A new string.</returns>
    internal string ValueOf(in CssToken token)
    {
        var raw = RawValueOf(token);

        if (!IsEncoded(token))
        {
            return raw.ToString();
        }

        var rented = ArrayPool<char>.Shared.Rent(raw.Length);
        var value = rented.AsSpan(0, Decoder(token).CopyTo(rented)).ToString();
        ArrayPool<char>.Shared.Return(rented);

        return value;
    }

    /// <summary>Gives the characters of a token's value without a string, for a name that is looked up.</summary>
    /// <param name="token">The token.</param>
    /// <param name="buffer">Where an escaped name is decoded, <see cref="NameLength"/> long.</param>
    /// <param name="name">Its characters.</param>
    /// <returns>Whether it may be a name that CSS has: one that is escaped and longer than the buffer is none, and empty.</returns>
    internal bool TryDecode(in CssToken token, Span<char> buffer, out ReadOnlySpan<char> name)
    {
        name = RawValueOf(token);

        if (!IsEncoded(token))
        {
            return true;
        }

        // An escape is never shorter than what it writes: a longer text may still be a short name, six digits and a space for each letter.
        var decoder = Decoder(token);
        var length = 0;

        while (decoder.TryRead(out var rune))
        {
            if (!rune.TryEncodeToUtf16(buffer[length..], out var written))
            {
                name = default;
                return false;
            }

            length += written;
        }

        name = buffer[..length];

        return true;
    }

    /// <summary>Gives whether the value of a token is a text, case included.</summary>
    /// <param name="token">The token.</param>
    /// <param name="text">The text.</param>
    /// <returns>Whether it is.</returns>
    internal bool ValueIs(in CssToken token, ReadOnlySpan<char> text) => IsEncoded(token) ? Decoder(token).ReadsAs(text) : RawValueOf(token).SequenceEqual(text);

    /// <summary>Gives whether the value of a token is a keyword, the case of ASCII letters aside.</summary>
    /// <param name="token">The token.</param>
    /// <param name="lowercase">The keyword, in lowercase ASCII.</param>
    /// <returns>Whether it is.</returns>
    internal bool ValueIsKeyword(in CssToken token, ReadOnlySpan<char> lowercase) =>
        IsEncoded(token)
            ? Decoder(token).ReadsAsKeyword(lowercase)
            : System.Text.Ascii.EqualsIgnoreCase(RawValueOf(token), lowercase);

    /// <summary>Gives whether a name is a custom property's: it starts with two hyphens, which an escape may write.</summary>
    /// <param name="token">The name.</param>
    /// <returns>Whether it is.</returns>
    internal bool IsCustomPropertyName(in CssToken token)
    {
        if (!IsEncoded(token))
        {
            return RawValueOf(token) is ['-', '-', ..];
        }

        var decoder = Decoder(token);

        return decoder.TryRead(out var first) && first.Value == '-' && decoder.TryRead(out var second) && second.Value == '-';
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_tokens.Length > 0)
        {
            ArrayPool<CssToken>.Shared.Return(_tokens);
            _tokens = [];
            Count = 0;

            // The list may still be held, by the task that gave it for one, and the text be of millions of characters.
            _text = string.Empty;
        }
    }

    private static bool IsEncoded(in CssToken token) => (token.Flags & CssTokenFlags.Encoded) != 0;

    /// <summary>Starts to read the characters of a token's value.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The reader.</returns>
    internal CssTextDecoder Decoder(in CssToken token) => new(RawValueOf(token), token.Kind == CssTokenKind.String);

    /// <summary>
    /// Adds the tokens read, and matches what opens with what closes: a closing character closes the block last opened if it is of its
    /// kind, and is a token like another if not. The blocks still open are a list through their own <see cref="CssToken.Match"/>.
    /// </summary>
    private void Add(CssTokenizer tokenizer)
    {
        var open = -1;

        for (var token = tokenizer.Read(); token.Kind != CssTokenKind.EndOfText; token = tokenizer.Read())
        {
            if (Count == _tokens.Length)
            {
                Grow();
            }

            if (token.IsOpening)
            {
                token = token.MatchedWith(open);
                open = Count;
            }
            else if (open >= 0 && token.Kind == ClosingOf(_tokens[open].Kind))
            {
                token = token.MatchedWith(open);
                var outer = _tokens[open].Match;
                _tokens[open] = _tokens[open].MatchedWith(Count);
                open = outer;
            }

            _tokens[Count++] = token;
        }

        while (open >= 0)
        {
            var outer = _tokens[open].Match;
            _tokens[open] = _tokens[open].MatchedWith(CssToken.NothingCloses);
            open = outer;
        }
    }

    private static CssTokenKind ClosingOf(CssTokenKind opening) => opening switch
    {
        CssTokenKind.OpenBrace => CssTokenKind.CloseBrace,
        CssTokenKind.OpenBracket => CssTokenKind.CloseBracket,
        _ => CssTokenKind.CloseParenthesis,
    };

    private void Grow()
    {
        var larger = ArrayPool<CssToken>.Shared.Rent((int)Math.Min(2L * _tokens.Length, Array.MaxLength));
        _tokens.AsSpan(0, Count).CopyTo(larger);
        ArrayPool<CssToken>.Shared.Return(_tokens);
        _tokens = larger;
    }
}
