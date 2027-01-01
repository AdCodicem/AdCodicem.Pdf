using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>Writes the text that stylesheets ask for, in the order of the document, which its counters and its quotes depend on (CSS Content 3, CSS Lists 3).</summary>
/// <remarks>
/// A rule of a few words can have each element of a document say a text of a million, change thousands of counters, or write one for each list it is in: what
/// they come to is held to what a document may be, as the text written in it is (<see cref="PdfRenderLimits.MaxDocumentLength"/>).
/// </remarks>
/// <param name="styles">The styles of the boxes.</param>
/// <param name="counters">The counter styles of the document.</param>
/// <param name="guard">Gives the limit, and says that it is reached.</param>
/// <param name="locate">Gives the place of an element.</param>
internal sealed class GeneratedContent(IBoxStyles styles, CounterStyles counters, LimitGuard guard, Func<IElement, HtmlLocation> locate)
{
    /// <summary>What a counter that is made counts for, which it weighs for as long as what it is in.</summary>
    private const int CounterLength = 64;

    /// <summary>The counter list items are numbered by (CSS Lists 3, section 4.6).</summary>
    private const string ListItem = "list-item";

    private readonly CounterScopes _scopes = new();
    private readonly StringBuilder _text = new();
    private long _left = guard.Limits.MaxDocumentLength;

    /// <summary>How many quotes are open.</summary>
    private int _quotes;

    /// <summary>Gives whether a part of an element is there: it has some <c>content</c>, if only an empty one.</summary>
    /// <param name="style">The style of the part.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsAsked(ComputedStyle style) => style.Content.Content is not KeywordValue { Keyword: Keyword.Normal or Keyword.None };

    /// <summary>Makes and changes the counters an element says, or a part of one, before what is in it is read (CSS Lists 3, section 4).</summary>
    /// <param name="style">Its style.</param>
    /// <param name="element">The element.</param>
    /// <param name="depth">How many elements are around it, or around the part.</param>
    /// <exception cref="PdfLimitExceededException">The limit is reached, and the options ask for an exception.</exception>
    internal void Count(ComputedStyle style, IElement element, int depth)
    {
        foreach (var (name, value) in new CounterChanges(style.Content.CounterReset))
        {
            if (!Take(CounterLength + CostOf(name), element))
            {
                return;
            }

            _scopes.Make(name, depth).Value = value;
        }

        var isItem = style.Box.Display == Keyword.ListItem;

        foreach (var (name, value) in new CounterChanges(style.Content.CounterIncrement))
        {
            if (CounterOf(name, element, depth) is not { } counter)
            {
                return;
            }

            counter.Add(value);
            isItem &= name != ListItem;
        }

        if (isItem)
        {
            CounterOf(ListItem, element, depth)?.Add(1);
        }

        foreach (var (name, value) in new CounterChanges(style.Content.CounterSet))
        {
            if (CounterOf(name, element, depth) is not { } counter)
            {
                return;
            }

            counter.Value = value;
        }
    }

    /// <summary>Ends the counters made in an element.</summary>
    /// <param name="depth">How many elements are around it.</param>
    internal void Leave(int depth) => _scopes.Leave(depth);

    /// <summary>Writes what <c>content</c> asks for.</summary>
    /// <param name="style">The style of the part of an element that asks.</param>
    /// <param name="source">The part.</param>
    /// <param name="language">The language around the element, which quotes are in.</param>
    /// <param name="depth">How many elements are around the part.</param>
    /// <param name="lines">Receives it.</param>
    /// <exception cref="PdfLimitExceededException">The limit is reached, and the options ask for an exception.</exception>
    internal void Write(ComputedStyle style, BoxSource source, string language, int depth, InlineContentBuilder lines)
    {
        // What comes after a slash is what is said of it, not what is shown.
        var content = style.Content.Content is ListValue { Separator: ListSeparator.Slash } spoken ? spoken.Items[0] : style.Content.Content;

        foreach (var item in content is ListValue list ? list.Items : [content])
        {
            // A rule can have a million items, for each of a million elements: once there is no room, none is looked at.
            if (_left <= 0)
            {
                break;
            }

            if (PageCounterIn(item) is { } counter)
            {
                if (!Take(1, source.Element))
                {
                    break;
                }

                Flush(style, source, lines);
                lines.Add(new PageCounterBox(styles.AnonymousIn(style), source, counter));
            }
            else if (item is FunctionValue { Name: Keyword.Counter or Keyword.Counters, Arguments: var arguments })
            {
                WriteCounter(arguments, source.Element, depth);
            }
            else
            {
                Append(TextOf(item, style, source.Element, language), source.Element);
            }
        }

        Flush(style, source, lines);
    }

    /// <summary>Writes the marker of a list item, unless its own <c>content</c> is what it shows (CSS Lists 3, section 3).</summary>
    /// <param name="item">The style of the list item.</param>
    /// <param name="style">The style of the marker.</param>
    /// <param name="source">The marker.</param>
    /// <param name="depth">How many elements are around it.</param>
    /// <param name="lines">Receives it.</param>
    /// <exception cref="PdfLimitExceededException">The limit is reached, and the options ask for an exception.</exception>
    internal void WriteMarker(ComputedStyle item, ComputedStyle style, BoxSource source, int depth, InlineContentBuilder lines)
    {
        // An image is not drawn yet: the type is what is shown where there is none.
        switch (item.List.ListStyleType)
        {
            case KeywordValue:
                break;

            case StringValue text:
                Append(text.Text, source.Element);
                break;

            case var type:
                if (CounterOf(ListItem, source.Element, depth) is { } counter)
                {
                    var used = counters.Of(type);
                    Append(used.Prefix, source.Element);
                    WriteCounter(used, counter.Value, source.Element);
                    Append(used.Suffix, source.Element);
                }

                break;
        }

        Flush(style, source, lines);
    }

    private static FunctionValue? PageCounterIn(StyleValue item) =>
        item is FunctionValue { Name: Keyword.Counter or Keyword.Counters } counter && NameIn(counter.Arguments) is "page" or "pages" ? counter : null;

    private static string NameIn(StyleValue arguments) => ((IdentValue)(arguments is ListValue list ? list.Items[0] : arguments)).Name;

    private void WriteCounter(StyleValue arguments, IElement element, int depth)
    {
        if (CounterOf(NameIn(arguments), element, depth) is not { } counter)
        {
            return;
        }

        var (separator, type) = arguments switch
        {
            ListValue { Items: [_, StringValue between, .. var last] } => (between.Text, last is [var named] ? named : null),
            ListValue { Items: [_, var named] } => (null, named),
            _ => (null, null),
        };

        if (type is KeywordValue)
        {
            return;
        }

        var style = type is null ? counters.Of(CounterStyles.Decimal) : counters.Of(type);

        if (separator is null)
        {
            WriteCounter(style, counter.Value, element);
            return;
        }

        List<Counter> around = [];

        for (var one = counter; one is not null && Take(1, element); one = one.Outer)
        {
            around.Add(one);
        }

        for (var index = around.Count - 1; index >= 0 && _left > 0; index--)
        {
            WriteCounter(style, around[index].Value, element);

            if (index > 0)
            {
                Append(separator, element);
            }
        }
    }

    private void WriteCounter(CounterStyle style, int value, IElement element)
    {
        var text = counters.Write(style, value, out var tried);

        if (Take(tried, element))
        {
            Append(text, element);
        }
    }

    /// <summary>Gives the innermost counter of a name, made where there is none; null where the limit is reached.</summary>
    private Counter? CounterOf(string name, IElement element, int depth)
    {
        if (_scopes.TryFind(name, out var counter))
        {
            return Take(CostOf(name), element) ? counter : null;
        }

        return Take(CounterLength + CostOf(name), element) ? _scopes.Make(name, depth) : null;
    }

    /// <summary>Gives what it counts for to find a counter or an attribute: its name is read each time, and may be as long as a stylesheet. Even a short one takes the time of some characters.</summary>
    private static long CostOf(string name) => 8 + (name.Length / 16);

    private string TextOf(StyleValue item, ComputedStyle style, IElement element, string language) => item switch
    {
        StringValue text => text.Text,
        KeywordValue { Keyword: Keyword.OpenQuote } => Quote(style, language, _quotes++, side: 0),
        KeywordValue { Keyword: Keyword.NoOpenQuote } => Silent(_quotes++),
        KeywordValue { Keyword: Keyword.CloseQuote } when _quotes > 0 => Quote(style, language, --_quotes, side: 1),
        KeywordValue { Keyword: Keyword.NoCloseQuote } when _quotes > 0 => Silent(--_quotes),
        FunctionValue { Name: Keyword.Attr, Arguments: ListValue { Items: [IdentValue name, .. var otherwise] } } =>
            AttributeOf(element, name.Name) ?? (otherwise is [StringValue text] ? text.Text : string.Empty),
        FunctionValue { Name: Keyword.Attr, Arguments: IdentValue name } => AttributeOf(element, name.Name) ?? string.Empty,

        // Images and what depends on the page have no text yet.
        _ => string.Empty,
    };

    private string? AttributeOf(IElement element, string name) => Take(CostOf(name), element) ? element.GetAttribute(name) : null;

    private static string Silent(int _) => string.Empty;

    private static string Quote(ComputedStyle style, string language, int depth, int side) => style.List.Quotes switch
    {
        ListValue { Items: var quotes } => ((StringValue)quotes[(Math.Min(depth, (quotes.Length / 2) - 1) * 2) + side]).Text,
        KeywordValue { Keyword: Keyword.None } => string.Empty,
        _ => UsualQuotes.Of(language)[(Math.Min(depth, 1) * 2) + side].ToString(),
    };

    private void Append(string text, IElement element)
    {
        // One that says nothing is counted too: a document can ask for as many, as many times as it has elements.
        if (Take(text.Length + 1L, element))
        {
            _text.Append(text);
        }
    }

    private void Flush(ComputedStyle style, BoxSource source, InlineContentBuilder lines)
    {
        lines.Add(_text.ToString(), style, source);
        _text.Clear();
    }

    /// <summary>Counts what is added to the document.</summary>
    /// <param name="length">How long it is.</param>
    /// <param name="element">What adds it.</param>
    /// <returns>Whether there is room for it. Once there was none there is none for anything else.</returns>
    private bool Take(long length, IElement element)
    {
        if (_left <= 0)
        {
            return false;
        }

        _left -= length;

        if (_left > 0)
        {
            return true;
        }

        var limit = guard.Limits.MaxDocumentLength;
        guard.Report(
            PdfDiagnosticCode.LimitDocumentLength,
            nameof(PdfRenderLimits.MaxDocumentLength),
            limit,
            string.Create(CultureInfo.InvariantCulture, $"The text and the counters that stylesheets add come to more than {limit} characters: what goes past is left out."),
            locate(element));

        return false;
    }
}

/// <summary>The counters that <c>counter-reset</c>, <c>counter-increment</c> or <c>counter-set</c> names, each with its number.</summary>
/// <param name="value">The computed value: names and numbers in turn, or <c>none</c>.</param>
internal ref struct CounterChanges(StyleValue value)
{
    private readonly ReadOnlySpan<StyleValue> _items = value is ListValue list ? list.Items : [];
    private int _index = -2;

    /// <summary>Gets a name and its number.</summary>
    public readonly (string Name, int Number) Current => (((IdentValue)_items[_index]).Name, (int)((NumberValue)_items[_index + 1]).Number);

    /// <summary>Gives itself, which <c>foreach</c> asks for.</summary>
    /// <returns>Itself.</returns>
    public readonly CounterChanges GetEnumerator() => this;

    /// <summary>Goes to the next.</summary>
    /// <returns>Whether there is one.</returns>
    public bool MoveNext() => (_index += 2) < _items.Length;
}
