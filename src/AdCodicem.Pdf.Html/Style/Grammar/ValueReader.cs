using System.Runtime.InteropServices;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// Reads the value of a declaration for the grammar of its property: where the grammar is in the tokens, and what was read before. One is used
/// for many values.
/// </summary>
internal sealed class ValueReader
{
    private readonly MathReader _math = new();
    private const int MostPiecesKept = 4096;

    private readonly List<Piece> _pieces = [];
    private readonly List<Piece> _moved = [];
    private CssTokenList _tokens = null!;
    private string _base = string.Empty;
    private Quirk _quirk;
    private int _position;
    private int _end;
    private int _wholeEnd;
    private int _keywordPosition = -1;
    private Keyword? _keyword;

    /// <summary>Gets whether nothing is left, in the function that is read if there is one.</summary>
    internal bool IsAtEnd
    {
        get
        {
            PassWhiteSpace();

            return _position >= _end;
        }
    }

    /// <summary>Gets the keyword that comes next; null where something else does.</summary>
    internal Keyword? Keyword
    {
        get
        {
            if (IsAtEnd)
            {
                return null;
            }

            // Every part of a grammar asks for the same.
            if (_keywordPosition != _position)
            {
                _keywordPosition = _position;
                _keyword = _tokens[_position].Kind == CssTokenKind.Ident && Keywords.TryFind(_tokens, _tokens[_position], out var keyword) ? keyword : null;
            }

            return _keyword;
        }
    }

    /// <summary>Gets the kind of what comes next.</summary>
    internal CssTokenKind Kind => IsAtEnd ? CssTokenKind.EndOfText : _tokens[_position].Kind;

    /// <summary>Starts to read a value.</summary>
    /// <param name="value">Its component values.</param>
    /// <param name="source">The name of the source it is written in, which its addresses are relative to.</param>
    /// <param name="quirk">What its property takes beside, outside functions.</param>
    internal void Start(CssComponentValues value, string source, Quirk quirk = Quirk.None)
    {
        _quirk = quirk;
        _tokens = value.Tokens;
        _position = value.Position;
        _end = value.End;
        _wholeEnd = value.End;
        _base = source;
        _keywordPosition = -1;
        _pieces.Clear();

        // What one long value took is not kept for the rest of the document.
        if (_pieces.Capacity > MostPiecesKept)
        {
            _pieces.Capacity = MostPiecesKept;
        }
    }

    /// <summary>Reads what a grammar takes, and no value that came before it.</summary>
    /// <param name="grammar">The grammar.</param>
    /// <returns>The value; null where the grammar does not take what comes, or takes nothing of it.</returns>
    internal StyleValue? Read(GrammarNode grammar)
    {
        var start = Mark();

        if (IsAtEnd || !grammar.Read(this))
        {
            return null;
        }

        if (_position == start.Position || _pieces.Count == start.Values)
        {
            Return(start);
            return null;
        }

        return Take(start.Values);
    }

    /// <summary>Reads a value that is all there is.</summary>
    /// <param name="grammar">What it must be.</param>
    /// <returns>The value; null where it is something else.</returns>
    internal StyleValue? ReadWhole(GrammarNode grammar) => Read(grammar) is { } value && IsAtEnd ? value : null;

    /// <summary>Gives where the reader is, past white space, so that two places are the same where nothing but white space is between.</summary>
    /// <returns>Its place.</returns>
    internal ReaderMark Mark()
    {
        PassWhiteSpace();

        return new ReaderMark(_position, _pieces.Count);
    }

    /// <summary>Goes back to where the reader was, and forgets what was read since.</summary>
    /// <param name="mark">The place.</param>
    internal void Return(ReaderMark mark)
    {
        _position = mark.Position;
        _pieces.RemoveRange(mark.Values, _pieces.Count - mark.Values);
    }

    /// <summary>Goes to a place without forgetting what was read.</summary>
    /// <param name="mark">The place.</param>
    internal void MoveTo(ReaderMark mark) => _position = mark.Position;

    /// <summary>Forgets values that were read.</summary>
    /// <param name="start">The index of the first.</param>
    /// <param name="end">The index past the last.</param>
    internal void Remove(int start, int end) => _pieces.RemoveRange(start, end - start);

    /// <summary>Puts parts that were read in another order.</summary>
    /// <param name="start">The index of the first value of any.</param>
    /// <param name="parts">The values of each part, in the order they are to have.</param>
    /// <param name="isRead">Whether each part has any.</param>
    internal void Arrange(int start, ReadOnlySpan<Range> parts, ReadOnlySpan<bool> isRead)
    {
        _moved.Clear();

        for (var index = 0; index < parts.Length; index++)
        {
            if (isRead[index])
            {
                _moved.AddRange(CollectionsMarshal.AsSpan(_pieces)[parts[index]]);
            }
        }

        CollectionsMarshal.AsSpan(_moved).CopyTo(CollectionsMarshal.AsSpan(_pieces)[start..]);
    }

    /// <summary>Adds a value to those read.</summary>
    /// <param name="value">The value.</param>
    internal void Add(StyleValue value) => _pieces.Add(new Piece(value, default));

    /// <summary>Takes what was read, as one value.</summary>
    /// <param name="start">The index of the first.</param>
    /// <returns>The value: a list where there are several, or none.</returns>
    internal StyleValue Take(int start)
    {
        var value = Build(CollectionsMarshal.AsSpan(_pieces)[start..]);
        _pieces.RemoveRange(start, _pieces.Count - start);

        return value;
    }

    /// <summary>Passes over the next component value.</summary>
    internal void Pass() => _position = _tokens.After(_position, _end);

    /// <summary>Reads a comma or a slash.</summary>
    /// <param name="separator">Which.</param>
    /// <returns>Whether it is what comes.</returns>
    internal bool ReadSeparator(ListSeparator separator)
    {
        if (IsAtEnd || !(separator == ListSeparator.Comma ? _tokens[_position].Kind == CssTokenKind.Comma : _tokens[_position].IsDelim('/')))
        {
            return false;
        }

        _position++;
        _pieces.Add(new Piece(null, separator));

        return true;
    }

    /// <summary>Goes into a function.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="outerEnd">What <see cref="Leave"/> is then given.</param>
    /// <returns>Whether it is what comes.</returns>
    internal bool Enter(Keyword name, out int outerEnd)
    {
        outerEnd = _end;

        if (IsAtEnd || _tokens[_position].Kind != CssTokenKind.Function || !Keywords.TryFind(_tokens, _tokens[_position], out var found) || found != name)
        {
            return false;
        }

        _end = Math.Min(_tokens[_position].Match, _end);
        _position++;

        return true;
    }

    /// <summary>Goes out of a function, past its parenthesis.</summary>
    /// <param name="outerEnd">The end of what the function is in.</param>
    internal void Leave(int outerEnd)
    {
        _position = Math.Min(_end + 1, outerEnd);
        _end = outerEnd;
    }

    /// <summary>Reads a number, with its unit if it has one, or a math function that gives one.</summary>
    /// <param name="kind">What it must measure.</param>
    /// <param name="min">The least it may be, which a function's result is brought to.</param>
    /// <param name="max">The most it may be, which a function's result is brought to.</param>
    /// <returns>Whether it is what comes.</returns>
    internal bool ReadNumeric(NumericKind kind, double min, double max)
    {
        if (IsAtEnd)
        {
            return false;
        }

        ref readonly var token = ref _tokens[_position];

        if (token.Kind == CssTokenKind.Function)
        {
            if (_math.Read(_tokens, _position, _end) is not { } calculation || !calculation.Type.Is(kind))
            {
                return false;
            }

            var result = MathExpression.Of(calculation).ToValue(kind, min, max);

            if (result is MathValue { Expression.Count: > MathExpression.MostWaiting })
            {
                return false;
            }

            Add(result);
            Pass();

            return true;
        }

        var number = token.Number;
        StyleValue? value = token.Kind switch
        {
            CssTokenKind.Number => kind switch
            {
                NumericKind.Number => new NumberValue(number),
                NumericKind.Integer when token.IsInteger => new NumberValue(Math.Clamp(number, int.MinValue, int.MaxValue)),
                NumericKind.Length or NumericKind.LengthPercentage when number == 0 => LengthValue.Zero,
                NumericKind.Length or NumericKind.LengthPercentage when _quirk == Quirk.Side || (_quirk == Quirk.Length && _end == _wholeEnd) => LengthValue.Of(number),
                _ => null,
            },
            CssTokenKind.Percentage when kind is NumericKind.Percentage or NumericKind.LengthPercentage => new PercentageValue(number),
            CssTokenKind.Dimension when CssUnit.TryFind(_tokens, token, out var unit) => ReadDimension(kind, unit, ref number),
            _ => null,
        };

        if (value is null || number < min || number > max)
        {
            return false;
        }

        Add(value);
        _position++;

        return true;
    }

    /// <summary>Reads a zero that is an angle.</summary>
    /// <returns>Whether it is what comes.</returns>
    internal bool ReadZeroAngle()
    {
        if (Kind != CssTokenKind.Number || _tokens[_position].Number != 0)
        {
            return false;
        }

        Add(new AngleValue(0));
        _position++;

        return true;
    }

    /// <summary>Reads a quoted text.</summary>
    /// <returns>Whether it is what comes.</returns>
    internal bool ReadString()
    {
        if (Kind != CssTokenKind.String)
        {
            return false;
        }

        Add(new StringValue(_tokens.ValueOf(_tokens[_position])));
        _position++;

        return true;
    }

    /// <summary>Reads the name of a feature of a font, a string (CSS Fonts 4, section 6.12).</summary>
    /// <returns>Whether it is what comes.</returns>
    internal bool ReadTag() =>
        Kind == CssTokenKind.String && _tokens.ValueOf(_tokens[_position]) is { Length: 4 } tag && !tag.AsSpan().ContainsAnyExceptInRange(' ', '~') && ReadString();

    /// <summary>Reads the data of a path, a string (CSS Shapes 1, section 3.1).</summary>
    /// <returns>Whether it is what comes.</returns>
    internal bool ReadPathData() => Kind == CssTokenKind.String && PathData.IsValid(_tokens.ValueOf(_tokens[_position])) && ReadString();

    /// <summary>Reads an address, quoted or not (CSS Values 4, section 4.5).</summary>
    /// <returns>Whether it is what comes.</returns>
    internal bool ReadUrl()
    {
        if (Kind == CssTokenKind.Url)
        {
            Add(new UrlValue(_tokens.ValueOf(_tokens[_position]), _base));
            _position++;

            return true;
        }

        var start = Mark();

        if (!Enter(Style.Keyword.Url, out var end) && !Enter(Style.Keyword.Src, out end))
        {
            return false;
        }

        var address = Kind == CssTokenKind.String ? _tokens.ValueOf(_tokens[_position++]) : null;
        var isWhole = IsAtEnd;
        Leave(end);

        if (address is null || !isWhole)
        {
            Return(start);
            return false;
        }

        Add(new UrlValue(address, _base));

        return true;
    }

    /// <summary>Reads a color.</summary>
    /// <returns>Whether it is what comes.</returns>
    internal bool ReadColor()
    {
        if (IsAtEnd)
        {
            return false;
        }

        ref readonly var token = ref _tokens[_position];
        StyleValue? color = _quirk == Quirk.Color && _end == _wholeEnd ? ColorFunctions.ReadQuirky(_tokens, token) : null;

        if (color is not null)
        {
            Add(color);
            _position++;

            return true;
        }

        switch (token.Kind)
        {
            case CssTokenKind.Ident:
                color = Keyword == Style.Keyword.Currentcolor ? Keywords.ValueOf(Style.Keyword.Currentcolor) : NamedColors.Find(_tokens, token) ?? SystemColors.Find(_tokens, token);
                break;
            case CssTokenKind.Hash:
                color = ColorFunctions.ReadHexadecimal(_tokens, token);
                break;
            case CssTokenKind.Function:
                return ReadColorFunction();
            default:
                return false;
        }

        if (color is null)
        {
            return false;
        }

        Add(color);
        _position++;

        return true;
    }

    /// <summary>Reads a name of the author's.</summary>
    /// <param name="excluded">The names it may not be.</param>
    /// <returns>Whether it is what comes.</returns>
    internal bool ReadIdent(ReadOnlySpan<string> excluded)
    {
        if (Kind != CssTokenKind.Ident || Keyword is Style.Keyword.Initial or Style.Keyword.Inherit or Style.Keyword.Unset or Style.Keyword.Revert or Style.Keyword.RevertLayer or Style.Keyword.Default)
        {
            return false;
        }

        ref readonly var token = ref _tokens[_position];

        foreach (var name in excluded)
        {
            if (_tokens.ValueIsKeyword(token, name))
            {
                return false;
            }
        }

        return ReadAnyIdent();
    }

    /// <summary>Reads a name.</summary>
    /// <returns>Whether it is what comes.</returns>
    internal bool ReadAnyIdent()
    {
        if (Kind != CssTokenKind.Ident)
        {
            return false;
        }

        Add(new IdentValue(_tokens.ValueOf(_tokens[_position])));
        _position++;

        return true;
    }

    /// <summary>Reads one name, its case included.</summary>
    /// <param name="name">The name.</param>
    /// <returns>Whether it is what comes.</returns>
    internal bool ReadName(string name) => Kind == CssTokenKind.Ident && _tokens.ValueIs(_tokens[_position], name) && ReadAnyIdent();

    /// <summary>Reads the name of a font family: a string, or names that a space joins (CSS Fonts 4, section 2.1.1).</summary>
    /// <returns>Whether it is what comes.</returns>
    internal bool ReadFamilyName()
    {
        if (Kind == CssTokenKind.String)
        {
            var quoted = _tokens.ValueOf(_tokens[_position]);

            // "serif" is a family of that name, and not the generic one: it stays between quotes.
            Add(Keywords.TryFind(quoted, out var keyword) && (IsGenericFamily(keyword) || WideValue.Of(keyword) is not null) ? new StringValue(quoted) : new IdentValue(quoted));
            _position++;

            return true;
        }

        var start = Mark();

        while (ReadIdent([]))
        {
        }

        var names = CollectionsMarshal.AsSpan(_pieces)[start.Values..];

        if (names.Length > 1)
        {
            var joined = new System.Text.StringBuilder();

            foreach (var name in names)
            {
                (joined.Length == 0 ? joined : joined.Append(' ')).Append(((IdentValue)name.Value!).Name);
            }

            Remove(start.Values, _pieces.Count);
            Add(new IdentValue(joined.ToString()));
        }

        return _pieces.Count > start.Values;
    }

    private static bool IsGenericFamily(Keyword keyword) => keyword is Style.Keyword.Serif or Style.Keyword.SansSerif or Style.Keyword.Monospace or Style.Keyword.Cursive
        or Style.Keyword.Fantasy or Style.Keyword.SystemUi or Style.Keyword.UiSerif or Style.Keyword.UiSansSerif or Style.Keyword.UiMonospace or Style.Keyword.UiRounded
        or Style.Keyword.Math;

    /// <summary>Reads names between brackets.</summary>
    /// <returns>Whether it is what comes.</returns>
    internal bool ReadLineNames()
    {
        if (Kind != CssTokenKind.OpenBracket)
        {
            return false;
        }

        var start = Mark();
        var end = _end;
        _end = Math.Min(_tokens[_position].Match, end);
        _position++;

        while (ReadIdent(["span", "auto"]))
        {
        }

        var isWhole = IsAtEnd;
        Leave(end);

        if (!isWhole)
        {
            Return(start);
            return false;
        }

        var names = new string[_pieces.Count - start.Values];

        for (var index = 0; index < names.Length; index++)
        {
            names[index] = ((IdentValue)_pieces[start.Values + index].Value!).Name;
        }

        Remove(start.Values, _pieces.Count);
        Add(new LineNamesValue(names));

        return true;
    }

    private static StyleValue? ReadDimension(NumericKind kind, CssUnit unit, ref double number)
    {
        if (unit.Kind != kind && !(unit.Kind == NumericKind.Length && kind == NumericKind.LengthPercentage))
        {
            return null;
        }

        if (unit.Relative is { } relative)
        {
            return new RelativeLengthValue(number, relative);
        }

        number = MathExpression.Finite(number * unit.Factor);

        return unit.Kind switch
        {
            NumericKind.Length => LengthValue.Of(number),
            NumericKind.Angle => new AngleValue(number),
            NumericKind.Time => new TimeValue(number),
            NumericKind.Resolution => new ResolutionValue(number),
            _ => new FlexibleValue(number),
        };
    }

    private bool ReadColorFunction()
    {
        var start = Mark();

        foreach (var name in (ReadOnlySpan<Keyword>)[Style.Keyword.Rgb, Style.Keyword.Rgba, Style.Keyword.Hsl, Style.Keyword.Hsla])
        {
            if (Enter(name, out var end))
            {
                var color = ColorFunctions.Read(this, isHsl: name is Style.Keyword.Hsl or Style.Keyword.Hsla);
                var isWhole = IsAtEnd;
                Leave(end);

                if (color is null || !isWhole)
                {
                    Return(start);
                    return false;
                }

                Remove(start.Values, _pieces.Count);
                Add(color);

                return true;
            }
        }

        return false;
    }

    /// <summary>Makes one value of several: lists of what commas separate, of what slashes do, then of what follows.</summary>
    private static StyleValue Build(ReadOnlySpan<Piece> pieces)
    {
        foreach (var separator in (ReadOnlySpan<ListSeparator>)[ListSeparator.Comma, ListSeparator.Slash])
        {
            var count = 1;

            foreach (var piece in pieces)
            {
                count += piece.Is(separator) ? 1 : 0;
            }

            if (count == 1)
            {
                continue;
            }

            var groups = new StyleValue[count];

            for (var index = 0; index < count; index++)
            {
                var length = 0;

                while (length < pieces.Length && !pieces[length].Is(separator))
                {
                    length++;
                }

                groups[index] = Build(pieces[..length]);
                pieces = pieces[Math.Min(length + 1, pieces.Length)..];
            }

            return new ListValue(separator, groups);
        }

        if (pieces.Length == 1)
        {
            return pieces[0].Value!;
        }

        var values = new StyleValue[pieces.Length];

        for (var index = 0; index < values.Length; index++)
        {
            values[index] = pieces[index].Value!;
        }

        return new ListValue(ListSeparator.Space, values);
    }

    private void PassWhiteSpace()
    {
        while (_position < _end && _tokens[_position].Kind == CssTokenKind.WhiteSpace)
        {
            _position++;
        }
    }

    /// <summary>A value, or what separates two.</summary>
    /// <param name="Value">The value; null for a separator.</param>
    /// <param name="Separator">What separates, where there is no value.</param>
    private readonly record struct Piece(StyleValue? Value, ListSeparator Separator)
    {
        /// <summary>Gives whether it is a separator.</summary>
        /// <param name="separator">Which.</param>
        /// <returns>Whether it is that one.</returns>
        internal bool Is(ListSeparator separator) => Value is null && Separator == separator;
    }
}
