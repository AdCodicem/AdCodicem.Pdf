using System.Text;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// The value of a declaration kept as text (CSS Custom Properties 1, section 2): what is between its variables, and for each variable where its
/// fallback ends. It is a list without depth, so that a fallback in a fallback costs no stack.
/// </summary>
internal sealed class TokenTemplate
{
    /// <summary>How many characters weigh as much as a token: a token may be as long as the text, and what a variable expands to is bounded.</summary>
    private const int CharactersForToken = 16;

    /// <summary>What is put between two parts, for the last token of one and the first of the next to stay two (CSS Syntax 3, section 9.2).</summary>
    private const string Joint = "/**/";

    private const string NoInset = "0px";

    private readonly string _text;
    private readonly Part[] _parts;

    /// <summary>The value of a text without a variable, one for all the elements that have it.</summary>
    private readonly CustomPropertyValue? _literal;

    private TokenTemplate(CustomPropertyValue literal) => (_text, _parts, _literal) = (string.Empty, [], literal);

    private TokenTemplate(string text, Part[] parts)
    {
        _text = text;
        _parts = parts;
        HasReference = Array.Exists(parts, part => part.Name is not null);
        _literal = parts is [{ Name: null } only] ? new CustomPropertyValue(text, only.Weight) : null;
    }

    /// <summary>Gets how many texts and variables it has.</summary>
    internal int PartCount => _literal is null ? _parts.Length : 1;

    /// <summary>Gets whether it has a variable.</summary>
    internal bool HasReference { get; }

    /// <summary>Gets whether it is a variable, without a fallback, and nothing else.</summary>
    internal bool IsReference => _parts is [{ Name: not null, HasFallback: false }];

    /// <summary>Gives whether a value has a variable, and so can only be read once it is known.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Whether it has.</returns>
    internal static bool HasVariable(CssComponentValues value)
    {
        for (var index = value.Position; index < value.End; index++)
        {
            if (IsVariable(value.Tokens, index) || IsEnvironment(value.Tokens, index))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Keeps a value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The template; null where no custom property may have such a value, or a variable is written wrong.</returns>
    internal static TokenTemplate? Read(CssComponentValues value)
    {
        value.PassWhiteSpace();

        return value.IsEmpty ? new TokenTemplate(string.Empty, [])
            : IsPlain(value.Tokens, value.Position, value.End) ? new TokenTemplate(LiteralOf(value.Tokens, value.Position, value.End))
            : new Builder(value.Tokens, value.Position, value.End).Read();
    }

    /// <summary>Finds a variable that is not known yet, among those the text needs: those of a fallback that is not used are not (section 3.1).</summary>
    /// <param name="scope">The custom properties.</param>
    /// <param name="part">Where to look from, zero first; where it is, when there is one.</param>
    /// <returns>Its name; null where none is left.</returns>
    internal CustomPropertyName? NextUnknown(CustomPropertyScope scope, ref int part)
    {
        while (part < _parts.Length)
        {
            if (_parts[part] is not { Name: { } name } reference)
            {
                part++;
            }
            else if (!scope.IsKnown(name))
            {
                return name;
            }
            else if (scope.Find(name) is not null)
            {
                part = reference.Next;
            }
            else if (reference.HasFallback)
            {
                part++;
            }
            else
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>Gives the value of the variable that is all there is, which is then the text's own: nothing is copied.</summary>
    /// <param name="scope">The custom properties.</param>
    /// <returns>The value; null where there is something else, or the variable has none.</returns>
    internal CustomPropertyValue? FindAlone(ICustomProperties scope) => IsReference ? scope.Find(_parts[0].Name!) : null;

    /// <summary>Puts variables in the text (section 3.1).</summary>
    /// <param name="scope">The custom properties, each of which that is needed is known.</param>
    /// <param name="limit">The most the result may weigh.</param>
    /// <param name="work">What was done, in what a value weighs, whatever came of it.</param>
    /// <param name="isOverLimit">Whether it would weigh more.</param>
    /// <returns>The text; null where a variable has no value and no fallback, or the result would weigh more.</returns>
    internal CustomPropertyValue? Expand(ICustomProperties scope, int limit, out int work, out bool isOverLimit)
    {
        isOverLimit = false;
        work = 0;

        if (_literal is not null || IsReference)
        {
            return _literal ?? FindAlone(scope);
        }

        var text = new StringBuilder();
        var tokens = 0L;
        var visited = 0;
        var index = 0;

        while (index < _parts.Length)
        {
            var part = _parts[index];
            var value = part.Name is null ? null : scope.Find(part.Name);
            visited++;
            work = Math.Max(visited, text.Length / CharactersForToken);

            if (part.Name is not null && value is null && !part.HasFallback)
            {
                return null;
            }

            var added = part.Name is null ? _text.AsSpan(part.Start, part.Length) : value is null ? [] : value.Text;
            tokens += value?.Weight ?? part.Weight;

            // What weighs nothing alone, a comment or what is put between two parts, doubles as the rest does.
            if (Math.Max(tokens, ((long)text.Length + Joint.Length + added.Length) / CharactersForToken) > limit)
            {
                isOverLimit = true;
                return null;
            }

            if (!added.IsEmpty)
            {
                Join(text).Append(added);
            }

            index = value is null ? index + 1 : part.Next;
        }

        var weight = Math.Max((int)tokens, text.Length / CharactersForToken);
        work = Math.Max(weight, visited);

        return new CustomPropertyValue(text.ToString(), weight);
    }

    /// <summary>Gives whether a value is one or a few words, as most are, which are kept as they are: <see cref="Builder"/> reads the others.</summary>
    private static bool IsPlain(CssTokenList tokens, int start, int end)
    {
        for (var index = start; index < end; index++)
        {
            ref readonly var token = ref tokens[index];

            if (token.Kind is not (CssTokenKind.Ident or CssTokenKind.Number or CssTokenKind.Dimension or CssTokenKind.Percentage or CssTokenKind.Hash or CssTokenKind.WhiteSpace or CssTokenKind.Comma)
                || (index == end - 1 && tokens.Text[token.End - 1] == '\\'))
            {
                return false;
            }
        }

        return true;
    }

    private static CustomPropertyValue LiteralOf(CssTokenList tokens, int start, int end)
    {
        var text = tokens.Text[tokens[start].Start..tokens[end - 1].End];

        return new CustomPropertyValue(text, WeightOf(end - start, text.Length));
    }

    private static int WeightOf(int tokens, int length) => tokens + (length / CharactersForToken);

    private static StringBuilder Join(StringBuilder text) => text.Length == 0 ? text : text.Append(Joint);

    private static bool IsVariable(CssTokenList tokens, int index) => tokens[index].Kind == CssTokenKind.Function && tokens.ValueIsKeyword(tokens[index], "var");

    private static bool IsEnvironment(CssTokenList tokens, int index) => tokens[index].Kind == CssTokenKind.Function && tokens.ValueIsKeyword(tokens[index], "env");

    /// <summary>A text, or a variable.</summary>
    /// <param name="Start">Where the text starts in the template's.</param>
    /// <param name="Length">Its length.</param>
    /// <param name="Weight">What it weighs.</param>
    /// <param name="Name">The variable; null for a text.</param>
    /// <param name="HasFallback">Whether the parts that follow, to <paramref name="Next"/>, are what there is where the variable has no value.</param>
    /// <param name="Next">The index of the part after the variable and its fallback.</param>
    private readonly record struct Part(int Start, int Length, int Weight, CustomPropertyName? Name = null, bool HasFallback = false, int Next = 0);

    /// <summary>Makes a template from tokens.</summary>
    private sealed class Builder(CssTokenList tokens, int position, int end)
    {
        private readonly StringBuilder _text = new();
        private readonly List<Part> _parts = [];

        /// <summary>What is open: what closes it, and for a variable, which has none here, the index of its part.</summary>
        private readonly Stack<(char Closing, int Variable)> _open = [];

        private int _start = tokens[position].Start;
        private int _count;

        internal TokenTemplate? Read()
        {
            for (var index = position; index < end; index++)
            {
                ref readonly var token = ref tokens[index];

                // A mark of importance and a semicolon end a value, unless they are in parentheses or the like (CSS Syntax 3, section 7.2).
                if (token.Kind is CssTokenKind.BadString or CssTokenKind.BadUrl || token.IsUnmatched
                    || ((token.Kind == CssTokenKind.Semicolon || token.IsDelim('!')) && (_open.Count == 0 || _open.Peek().Variable >= 0)))
                {
                    return null;
                }

                var isEnvironment = IsEnvironment(tokens, index);

                if (isEnvironment || IsVariable(tokens, index))
                {
                    AddText(token.Start);

                    if (!ReadVariable(ref index, isEnvironment))
                    {
                        return null;
                    }
                }
                else if (token.IsOpening)
                {
                    _count++;
                    _open.Push((token.Kind switch { CssTokenKind.OpenBrace => '}', CssTokenKind.OpenBracket => ']', _ => ')' }, -1));
                }
                else if (token.Kind is CssTokenKind.CloseBrace or CssTokenKind.CloseBracket or CssTokenKind.CloseParenthesis && _open.Pop() is { Closing: '\0', Variable: var variable })
                {
                    AddText(token.Start);
                    EndVariable(variable);
                    _start = token.End;
                }
                else
                {
                    _count++;
                }
            }

            return Close();
        }

        /// <summary>Ends what the text ends before it is closed: once put elsewhere, it must not take what follows it.</summary>
        private TokenTemplate Close()
        {
            ref readonly var last = ref tokens[end - 1];
            var isCut = last.Kind is CssTokenKind.String or CssTokenKind.Url && (last.Flags & CssTokenFlags.Unterminated) != 0;

            // A backslash that ends the text escapes nothing in a string, and is U+FFFD elsewhere (CSS Syntax 3, sections 4.3.5 and 4.3.7): an escaped U+FFFD is
            // the same.
            var hasLoneBackslash = (isCut || last.Kind is not CssTokenKind.String) && HasLoneBackslash(last);
            AddText(Math.Max(hasLoneBackslash && last.Kind is CssTokenKind.String ? last.End - 1 : last.End, _start));

            if (hasLoneBackslash && last.Kind is not CssTokenKind.String)
            {
                AddLiteral("\uFFFD");
            }

            if (isCut)
            {
                AddLiteral(last.Kind == CssTokenKind.Url ? ")" : tokens.Text[last.Start..(last.Start + 1)]);
            }

            while (_open.TryPop(out var opened))
            {
                if (opened.Variable >= 0)
                {
                    EndVariable(opened.Variable);
                }
                else
                {
                    AddLiteral(opened.Closing.ToString());
                }
            }

            return new TokenTemplate(_text.ToString(), [.. _parts]);
        }

        private bool HasLoneBackslash(in CssToken token)
        {
            var count = 0;

            while (count < token.Length && tokens.Text[token.End - 1 - count] == '\\')
            {
                count++;
            }

            return count % 2 == 1;
        }

        /// <summary>
        /// Reads a variable to its comma, or to its end where it has no fallback. One of the environment (CSS Environment Variables 1, section 2) is the
        /// zero of a page nothing is cut from, or has a name no custom property has, and so no value.
        /// </summary>
        private bool ReadVariable(ref int index, bool isEnvironment)
        {
            var close = Math.Min(tokens[index].Match, end);
            var next = PassWhiteSpace(index + 1, close);

            if (next == close || tokens[next].Kind != CssTokenKind.Ident || tokens.IsCustomPropertyName(tokens[next]) == isEnvironment)
            {
                return false;
            }

            var name = tokens.ValueOf(tokens[next]);
            next = PassWhiteSpace(next + 1, close);

            if (isEnvironment && name is "safe-area-inset-top" or "safe-area-inset-right" or "safe-area-inset-bottom" or "safe-area-inset-left")
            {
                _parts.Add(new Part(_text.Length, NoInset.Length, 1));
                _text.Append(NoInset);
                _start = close < end ? tokens[close].End : tokens[end - 1].End;
                index = close;

                return true;
            }

            if (next == close)
            {
                _parts.Add(new Part(0, 0, 0, name, HasFallback: false, _parts.Count + 1));
                _start = close < end ? tokens[close].End : tokens[end - 1].End;
                index = close;

                return true;
            }

            if (tokens[next].Kind != CssTokenKind.Comma)
            {
                return false;
            }

            _open.Push(('\0', _parts.Count));
            _parts.Add(new Part(0, 0, 0, name, HasFallback: true));
            _start = tokens[next].End;
            index = next;

            return true;
        }

        private int PassWhiteSpace(int index, int close)
        {
            while (index < close && tokens[index].Kind == CssTokenKind.WhiteSpace)
            {
                index++;
            }

            return index;
        }

        private void EndVariable(int variable) => _parts[variable] = _parts[variable] with { Next = _parts.Count };

        private void AddText(int to)
        {
            if (to > _start)
            {
                _parts.Add(new Part(_text.Length, to - _start, WeightOf(_count, to - _start)));
                _text.Append(tokens.Text, _start, to - _start);
            }

            _start = to;
            _count = 0;
        }

        /// <summary>Adds to the last text, or makes one.</summary>
        private void AddLiteral(string text)
        {
            if (_parts is [.., { Name: null } last] && last.Start + last.Length == _text.Length)
            {
                _parts[^1] = last with { Length = last.Length + text.Length, Weight = last.Weight + text.Length };
            }
            else if (text.Length > 0)
            {
                _parts.Add(new Part(_text.Length, text.Length, text.Length));
            }

            _text.Append(text);
        }
    }
}
