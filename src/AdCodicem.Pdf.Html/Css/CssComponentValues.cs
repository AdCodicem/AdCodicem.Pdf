namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// Reads component values one after the other (CSS Syntax 3, section 5.5.7): a token, or a block or a function whole, whose own values
/// <see cref="Inside"/> reads. Nothing here recurses; a reader that does, as a grammar with blocks in blocks asks, bounds its own depth.
/// </summary>
internal ref struct CssComponentValues
{
    private readonly int _end;
    private int _position;

    /// <summary>Starts to read a range of tokens.</summary>
    /// <param name="tokens">The tokens.</param>
    /// <param name="start">The index of the first.</param>
    /// <param name="end">The index past the last.</param>
    internal CssComponentValues(CssTokenList tokens, int start, int end)
    {
        Tokens = tokens;
        _position = start;
        _end = end;
    }

    /// <summary>Gets the tokens.</summary>
    internal CssTokenList Tokens { get; }

    /// <summary>Gets whether nothing remains.</summary>
    internal readonly bool IsEmpty => _position >= _end;

    /// <summary>Gets the index of the next value's first token.</summary>
    internal readonly int Position => _position;

    /// <summary>Gets the index past the last token.</summary>
    internal readonly int End => _end;

    /// <summary>Gets the first token of the next value, which must be there.</summary>
    internal readonly ref readonly CssToken Current => ref Tokens[_position];

    /// <summary>Gets the kind of the next value's first token, <see cref="CssTokenKind.EndOfText"/> where nothing remains.</summary>
    internal readonly CssTokenKind Kind => IsEmpty ? CssTokenKind.EndOfText : Current.Kind;

    /// <summary>Gets the values in the next one, a block or a function.</summary>
    internal readonly CssComponentValues Inside => new(Tokens, _position + 1, Math.Min(Current.Match, _end));

    /// <summary>Passes over the next value, whole.</summary>
    internal void Pass() => _position = Tokens.After(_position, _end);

    /// <summary>Passes over white space.</summary>
    /// <returns>Whether there was any.</returns>
    internal bool PassWhiteSpace()
    {
        var start = _position;

        while (Kind == CssTokenKind.WhiteSpace)
        {
            _position++;
        }

        return _position > start;
    }

    /// <summary>Reads an address or the name of a namespace, a text or <c>url()</c>, and passes over it.</summary>
    /// <returns>What it is; null where the next value is none.</returns>
    internal string? PassAddress()
    {
        var asked = this;

        if (Kind == CssTokenKind.Function && Tokens.ValueIsKeyword(Current, "url"))
        {
            // Modifiers may follow the text (CSS Values 4, section 4.5): none is known.
            asked = Inside;
            asked.PassWhiteSpace();
        }

        if (asked.Kind != CssTokenKind.String && !(asked.Kind == CssTokenKind.Url && asked.Position == Position))
        {
            return null;
        }

        Pass();

        return Tokens.ValueOf(asked.Current);
    }

    /// <summary>
    /// Reads the values to the next comma that is in no block, and passes over that comma (section 5.4.10): while something remains, a
    /// list has one more group.
    /// </summary>
    /// <returns>The values, none between two commas.</returns>
    internal CssComponentValues ReadToComma()
    {
        var start = _position;

        while (!IsEmpty && Current.Kind != CssTokenKind.Comma)
        {
            Pass();
        }

        var group = new CssComponentValues(Tokens, start, _position);
        _position = Math.Min(_position + 1, _end);

        return group;
    }

    /// <summary>Reads the one value there is, white space aside (section 5.4.8).</summary>
    /// <param name="value">The value, alone.</param>
    /// <returns>Whether there is one, and no other.</returns>
    internal bool TryReadOnly(out CssComponentValues value)
    {
        PassWhiteSpace();
        var start = _position;

        if (IsEmpty)
        {
            value = this;
            return false;
        }

        Pass();
        value = new CssComponentValues(Tokens, start, _position);
        PassWhiteSpace();

        return IsEmpty;
    }
}
