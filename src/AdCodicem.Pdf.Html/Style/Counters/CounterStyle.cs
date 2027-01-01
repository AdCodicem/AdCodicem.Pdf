using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>A counter style with everything it is made of, whatever it was taken from (CSS Counter Styles 3, section 2). Immutable.</summary>
/// <param name="system">How it makes a text of a number.</param>
/// <param name="details">What is said beside that.</param>
internal sealed class CounterStyle(CounterSystem system, CounterStyleDetails details)
{
    private readonly CounterRange[] _ranges = details.Ranges is { Length: > 0 } ranges ? ranges : [system.Range];
    private readonly CounterSign _sign = details.Sign ?? CounterSign.Hyphen;
    private readonly CounterPad _pad = details.Pad ?? default;

    /// <summary>Gets how it makes a text of a number.</summary>
    internal CounterSystem System { get; } = system;

    /// <summary>Gets what is said beside that, as far as it is.</summary>
    internal CounterStyleDetails Details { get; } = details;

    /// <summary>Gets what a marker has before the number.</summary>
    internal string Prefix { get; } = details.Prefix ?? string.Empty;

    /// <summary>Gets what a marker has after the number.</summary>
    internal string Suffix { get; } = details.Suffix ?? ". ";

    /// <summary>Gets the name of the style that writes the numbers this one does not.</summary>
    internal string Fallback { get; } = details.Fallback ?? CounterStyles.Decimal;

    /// <summary>Gives the style a value names nowhere: that of <c>symbols()</c> (section 4).</summary>
    /// <param name="value">The function.</param>
    /// <returns>The style.</returns>
    internal static CounterStyle Of(FunctionValue value)
    {
        var items = value.Arguments is ListValue list ? list.Items : [value.Arguments];
        var kind = items[0] is KeywordValue { Keyword: var keyword } ? keyword : Keyword.Symbolic;
        List<string> symbols = [];

        foreach (var item in items)
        {
            if (item is StringValue symbol)
            {
                symbols.Add(symbol.Text);
            }
        }

        return new CounterStyle(CounterStyleRule.SystemOf(kind, 1, [.. symbols])!, new CounterStyleDetails { Suffix = " " });
    }

    /// <summary>Writes a number, without what a marker has around it.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The text; null where the style has none for it.</returns>
    internal string? Write(int value)
    {
        if (!CounterRange.AnyHas(_ranges, value))
        {
            return null;
        }

        var hasSign = value < 0 && System.UsesSign;

        if (System.Write(hasSign ? -(long)value : value) is not { } text)
        {
            return null;
        }

        // A text already longer than any made of several symbols is one symbol, which is not counted each time it is shown.
        if (_pad.Symbol is { Length: > 0 } symbol && text.Length <= CounterSystem.MostLength)
        {
            var missing = _pad.Length - CounterSign.LengthOf(text) - (hasSign ? _sign.Length : 0);

            if ((long)missing * symbol.Length > CounterSystem.MostLength)
            {
                return null;
            }

            text = missing > 0 ? new StringBuilder().Insert(0, symbol, missing).Append(text).ToString() : text;
        }

        return hasSign ? _sign.Before + text + _sign.After : text;
    }
}

/// <summary>What is said of a counter style beside its system: null for what is not said, which has its initial value or that of the style it extends.</summary>
internal sealed record CounterStyleDetails
{
    /// <summary>Gets what is around a number below zero.</summary>
    internal CounterSign? Sign { get; init; }

    /// <summary>Gets what a marker has before the number.</summary>
    internal string? Prefix { get; init; }

    /// <summary>Gets what a marker has after the number.</summary>
    internal string? Suffix { get; init; }

    /// <summary>Gets the numbers it writes, as <see cref="CounterRange.Merge"/> gives them: none for those of its system.</summary>
    internal CounterRange[]? Ranges { get; init; }

    /// <summary>Gets what a number is made longer with.</summary>
    internal CounterPad? Pad { get; init; }

    /// <summary>Gets the name of the style that writes the numbers it does not.</summary>
    internal string? Fallback { get; init; }

    /// <summary>Gives what is said with, for what is not, what the style it extends says.</summary>
    /// <param name="extended">That style's.</param>
    /// <returns>Both.</returns>
    internal CounterStyleDetails Over(CounterStyleDetails extended) => new()
    {
        Sign = Sign ?? extended.Sign,
        Prefix = Prefix ?? extended.Prefix,
        Suffix = Suffix ?? extended.Suffix,
        Ranges = Ranges ?? extended.Ranges,
        Pad = Pad ?? extended.Pad,
        Fallback = Fallback ?? extended.Fallback,
    };
}

/// <summary>What is around a number below zero. The styles that extend the one that says it share it.</summary>
/// <param name="before">Before it.</param>
/// <param name="after">After it.</param>
internal sealed class CounterSign(string before, string after)
{
    /// <summary>Gets a hyphen before it.</summary>
    internal static CounterSign Hyphen { get; } = new("-", string.Empty);

    /// <summary>Gets what is before the number.</summary>
    internal string Before { get; } = before;

    /// <summary>Gets what is after the number.</summary>
    internal string After { get; } = after;

    /// <summary>Gets how long both are, in characters as a reader sees them: found once, since they may be as long as a stylesheet.</summary>
    internal int Length { get; } = LengthOf(before) + LengthOf(after);

    /// <summary>Gives how long a text is, in characters as a reader sees them.</summary>
    /// <param name="text">The text.</param>
    /// <returns>Its length.</returns>
    internal static int LengthOf(string text) => new StringInfo(text).LengthInTextElements;
}

/// <summary>What a number is made longer with.</summary>
/// <param name="Length">How long it is then, in characters as a reader sees them.</param>
/// <param name="Symbol">What is put before it, as often as it takes.</param>
internal readonly record struct CounterPad(int Length, string Symbol);
