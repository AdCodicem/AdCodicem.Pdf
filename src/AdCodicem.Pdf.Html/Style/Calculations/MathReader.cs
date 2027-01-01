using System.Runtime.InteropServices;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// Reads the math functions of CSS Values 4 (section 10) from the tokens of a value, operators by their precedence, with a stack of its own: a
/// document may nest parentheses as deep as it is long.
/// </summary>
internal sealed class MathReader
{
    private readonly List<MathNode> _values = [];
    private readonly List<char> _operators = [];
    private readonly List<Frame> _frames = [];

    /// <summary>Reads a function.</summary>
    /// <param name="tokens">The tokens.</param>
    /// <param name="start">The index of the function's token.</param>
    /// <param name="end">The end of the tokens it is among.</param>
    /// <returns>The calculation; null where it is not one.</returns>
    internal MathNode? Read(CssTokenList tokens, int start, int end)
    {
        _values.Clear();
        _operators.Clear();
        _frames.Clear();

        return Find(tokens, tokens[start]) is { } function && ReadAll(tokens, function, start, tokens.After(start, end)) ? _values[0] : null;
    }

    private bool ReadAll(CssTokenList tokens, MathFunction function, int start, int end)
    {
        _frames.Add(new Frame(function));
        var needsValue = true;

        for (var index = start + 1; index < end; index++)
        {
            ref readonly var token = ref tokens[index];

            if (token.Kind == CssTokenKind.WhiteSpace)
            {
                continue;
            }

            if (needsValue)
            {
                if (TryOpen(tokens, token))
                {
                    continue;
                }

                if (token.Kind == CssTokenKind.Ident && TryReadStrategy(tokens, ref index, end))
                {
                    continue;
                }

                if (token.Kind == CssTokenKind.Ident && TryReadNoMost(tokens, index, end))
                {
                    needsValue = false;
                    continue;
                }

                if (ReadValue(tokens, token) is not { } value)
                {
                    return false;
                }

                _values.Add(value);
                needsValue = false;
                continue;
            }

            switch (token.Kind)
            {
                case CssTokenKind.CloseParenthesis:
                    if (!Close())
                    {
                        return false;
                    }

                    break;
                case CssTokenKind.Comma:
                    if (!EndArgument())
                    {
                        return false;
                    }

                    needsValue = true;
                    break;
                case CssTokenKind.Delim when token.Delim is '*' or '/':
                case CssTokenKind.Delim when token.Delim is '+' or '-' && tokens[index - 1].Kind == CssTokenKind.WhiteSpace && index + 1 < end && tokens[index + 1].Kind == CssTokenKind.WhiteSpace:
                    if (!Reduce(token.Delim is '*' or '/' ? 2 : 1))
                    {
                        return false;
                    }

                    _operators.Add(token.Delim);
                    needsValue = true;
                    break;
                default:
                    return false;
            }
        }

        // What nothing closes ends with the text.
        while (_frames.Count > 0)
        {
            if (needsValue || !Close())
            {
                return false;
            }
        }

        return true;
    }

    private static MathFunction? Find(CssTokenList tokens, in CssToken token) =>
        token.Kind == CssTokenKind.Function && Keywords.TryFind(tokens, token, out var name) ? MathFunction.Find(name) : null;

    private static MathNode? ReadValue(CssTokenList tokens, in CssToken token)
    {
        switch (token.Kind)
        {
            case CssTokenKind.Number:
                return MathNode.Of(token.Number, MathUnit.Number);
            case CssTokenKind.Percentage:
                return MathNode.Of(token.Number, MathUnit.Percent);
            case CssTokenKind.Dimension when CssUnit.TryFind(tokens, token, out var unit):
                return unit switch
                {
                    { Relative: { } relative } => MathNode.Of(token.Number, (MathUnit)((int)MathUnit.FirstRelative + (int)relative)),
                    { Kind: NumericKind.Length } => MathNode.Of(token.Number * unit.Factor, MathUnit.Pixels),
                    { Kind: NumericKind.Angle } => MathNode.Of(token.Number * unit.Factor, MathUnit.Degrees),
                    { Kind: NumericKind.Time } => MathNode.Of(token.Number * unit.Factor, MathUnit.Seconds),
                    { Kind: NumericKind.Resolution } => MathNode.Of(token.Number * unit.Factor, MathUnit.Dots),
                    _ => null,
                };
            case CssTokenKind.Ident:
                return Keywords.TryFind(tokens, token, out var name)
                    ? name switch
                    {
                        Keyword.E => MathNode.Of(Math.E, MathUnit.Number),
                        Keyword.Pi => MathNode.Of(Math.PI, MathUnit.Number),
                        Keyword.Infinity => MathNode.Of(double.PositiveInfinity, MathUnit.Number),
                        Keyword.MinusInfinity => MathNode.Of(double.NegativeInfinity, MathUnit.Number),
                        Keyword.NaN => MathNode.Of(double.NaN, MathUnit.Number),
                        _ => null,
                    }
                    : null;
            default:
                return null;
        }
    }

    private bool TryOpen(CssTokenList tokens, in CssToken token)
    {
        var function = token.Kind == CssTokenKind.OpenParenthesis ? MathFunction.Group : Find(tokens, token);

        if (function is null)
        {
            return false;
        }

        _frames.Add(new Frame(function) { FirstValue = _values.Count, FirstOperator = _operators.Count });

        return true;
    }

    /// <summary>Reads what is no value: how <c>round()</c> rounds, and the bound <c>clamp()</c> is not given.</summary>
    private bool TryReadStrategy(CssTokenList tokens, ref int index, int end)
    {
        ref var frame = ref CollectionsMarshal.AsSpan(_frames)[^1];
        var arguments = _values.Count - frame.FirstValue;

        // Alone between its commas: nothing of the argument was read.
        if (_operators.Count > frame.FirstOperator || arguments != frame.Count || !Keywords.TryFind(tokens, tokens[index], out var name))
        {
            return false;
        }

        if (frame.Function.Operation == MathOperation.RoundNearest && arguments == 0 && !frame.HasStrategy)
        {
            MathOperation? operation = name switch
            {
                Keyword.Nearest => MathOperation.RoundNearest,
                Keyword.Up => MathOperation.RoundUp,
                Keyword.Down => MathOperation.RoundDown,
                Keyword.ToZero => MathOperation.RoundToZero,
                _ => null,
            };

            if (operation is { } strategy && PassComma(tokens, ref index, end))
            {
                frame.HasStrategy = true;
                frame.Strategy = strategy;
                return true;
            }
        }

        // clamp(none, a, b) is clamp(-infinity, a, b), in the unit of a, which its type is then taken from.
        if (frame.Function.Operation == MathOperation.Clamp && name == Keyword.None && arguments == 0 && !frame.HasNoLeast && PassComma(tokens, ref index, end))
        {
            frame.HasNoLeast = true;
            return true;
        }

        return false;
    }

    /// <summary>Reads the most <c>clamp()</c> is not given, its last argument.</summary>
    private bool TryReadNoMost(CssTokenList tokens, int index, int end)
    {
        ref var frame = ref CollectionsMarshal.AsSpan(_frames)[^1];
        var arguments = _values.Count - frame.FirstValue;

        if (frame.Function.Operation != MathOperation.Clamp || frame.HasNoMost || _operators.Count > frame.FirstOperator || arguments != frame.Count
            || arguments + (frame.HasNoLeast ? 1 : 0) != 2 || !tokens.ValueIsKeyword(tokens[index], "none"))
        {
            return false;
        }

        for (index++; index < end && tokens[index].Kind != CssTokenKind.CloseParenthesis; index++)
        {
            if (tokens[index].Kind != CssTokenKind.WhiteSpace)
            {
                return false;
            }
        }

        frame.HasNoMost = true;

        return true;
    }

    private static bool PassComma(CssTokenList tokens, ref int index, int end)
    {
        var next = index + 1;

        while (next < end && tokens[next].Kind == CssTokenKind.WhiteSpace)
        {
            next++;
        }

        if (next == end || tokens[next].Kind != CssTokenKind.Comma)
        {
            return false;
        }

        index = next;

        return true;
    }

    private bool EndArgument()
    {
        ref var frame = ref CollectionsMarshal.AsSpan(_frames)[^1];
        frame.Count++;

        return frame.Function.Operation != MathOperation.Value && Reduce(0);
    }

    private bool Close()
    {
        if (!Reduce(0))
        {
            return false;
        }

        var frame = _frames[^1];
        _frames.RemoveAt(_frames.Count - 1);

        if (frame.Function.Operation == MathOperation.Value)
        {
            return true;
        }

        if (frame.Function.Operation == MathOperation.RoundNearest && _values.Count == frame.FirstValue + 1 && _values[^1].Type.IsNumber)
        {
            _values.Add(MathNode.Of(1, MathUnit.Number));
        }

        var values = CollectionsMarshal.AsSpan(_values)[frame.FirstValue..];
        var node = frame switch
        {
            { HasNoLeast: true, HasNoMost: true } => values.Length == 1 ? values[0] : null,
            { HasNoLeast: true } => values.Length == 2 ? MathNode.Apply(MathOperation.Min, values) : null,
            { HasNoMost: true } => values.Length == 2 ? MathNode.Apply(MathOperation.Max, values) : null,
            { HasStrategy: true } => MathNode.Apply(frame.Strategy, values),
            _ => MathNode.Apply(frame.Function.Operation, values),
        };

        if (node is null)
        {
            return false;
        }

        _values.RemoveRange(frame.FirstValue, values.Length);
        _values.Add(node);

        return true;
    }

    /// <summary>Does the operators of the function being read that bind at least as tight as the next one, from the last.</summary>
    private bool Reduce(int precedence)
    {
        var first = _frames[^1].FirstOperator;

        while (_operators.Count > first && (_operators[^1] is '*' or '/' ? 2 : 1) >= precedence)
        {
            var (left, right) = (_values[^2], _values[^1]);
            var node = _operators[^1] switch
            {
                '*' => MathNode.Multiply(left, right),
                '/' => MathNode.Divide(left, right),
                var sign => MathNode.Add(left, right, sign == '-' ? -1 : 1),
            };

            if (node is null)
            {
                return false;
            }

            _operators.RemoveAt(_operators.Count - 1);
            _values.RemoveAt(_values.Count - 1);
            _values[^1] = node;
        }

        return true;
    }

    /// <summary>A function, or a parenthesis, being read.</summary>
    private struct Frame(MathFunction function)
    {
        /// <summary>The function.</summary>
        internal readonly MathFunction Function = function;

        /// <summary>The index of the first of its values.</summary>
        internal int FirstValue;

        /// <summary>The index of the first of its operators.</summary>
        internal int FirstOperator;

        /// <summary>How many of its arguments a comma ended.</summary>
        internal int Count;

        /// <summary>How it rounds, where it says it.</summary>
        internal MathOperation Strategy;

        /// <summary>Whether it says how it rounds.</summary>
        internal bool HasStrategy;

        /// <summary>Whether its least is <c>none</c>.</summary>
        internal bool HasNoLeast;

        /// <summary>Whether its most is <c>none</c>.</summary>
        internal bool HasNoMost;
    }
}
