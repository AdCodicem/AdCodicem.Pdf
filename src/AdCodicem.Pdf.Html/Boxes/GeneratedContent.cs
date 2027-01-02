using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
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
/// <param name="scopes">The counters and the quotes there are, which one section of a document leaves to the next.</param>
internal sealed class GeneratedContent(IBoxStyles styles, CounterStyles counters, LimitGuard guard, Func<IElement, HtmlLocation> locate, CounterScopes scopes)
{
    /// <summary>Gives the place of an element.</summary>
    /// <param name="element">The element.</param>
    /// <returns>Its place.</returns>
    internal HtmlLocation Locate(IElement element) => locate(element);

    /// <summary>What a counter that is made counts for, which it weighs for as long as what it is in.</summary>
    private const int CounterLength = 64;

    /// <summary>The counter list items are numbered by (CSS Lists 3, section 4.6).</summary>
    private const string ListItem = "list-item";

    /// <summary>The counter of the pages.</summary>
    private const string Page = "page";

    /// <summary>The counter of how many pages there are.</summary>
    internal const string Pages = "pages";

    /// <summary>The counter of how many pages there are in the group of pages a page is in, which no specification has one for (CSS GCPM 3, section 3.2).</summary>
    internal const string GroupPages = "-adcp-group-pages";

    /// <summary>What each page may have in its margins, beside what the document may: a document of any length has its headers, and no text is set again on each page for nothing.</summary>
    /// <remarks>The most pages there may be come to some hundred million characters, a few times what the document may have. What a page does not use is not for the next.</remarks>
    private const int PageAllowance = 2_048;

    private readonly StringBuilder _text = new();
    private long _left = guard.Limits.MaxDocumentLength;

    /// <summary>What is left of what the page may have beside.</summary>
    private long _leftOfPage;

    /// <summary>Gets what gives the strings of the page whose margins are written (CSS GCPM 3, section 1.1.2); null where it is the document that is.</summary>
    internal RunningContent? Running { get; init; }

    /// <summary>Gets what keeps room for how many pages there are; null where it is the document that is written.</summary>
    internal PageTotals? Totals { get; init; }

    /// <summary>Gets how many pages there are where the text of the document says it; null where that is not known, nor asked for again once it is.</summary>
    internal TotalInText? Total { get; init; }

    /// <summary>Gets what is told of a counter that the text cannot have; null where nothing is.</summary>
    internal RenderFindings? Findings { get; init; }

    /// <summary>Gets or sets a value indicating whether what is written is of an element that runs, whose counters of the pages are written on each page.</summary>
    internal bool IsInRunning { get; set; }

    /// <summary>Gets or sets what receives the parts of the text written, beside the lines they go in; null where nothing asks for them.</summary>
    internal List<StringPart>? Copy { get; set; }

    /// <summary>Gets how much was added to the document so far.</summary>
    internal long Added => guard.Limits.MaxDocumentLength - _left;

    /// <summary>Gets how many counters of the pages were written so far.</summary>
    internal int PageCounters { get; private set; }

    /// <summary>Gives whether a counter is that of all the pages, whose value is known once the last is laid out.</summary>
    /// <param name="counter">A counter of the pages.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsOfAllPages(FunctionValue counter) => NameIn(counter.Arguments) != Page;

    /// <summary>Gives whether a counter is that of the pages of the group a page is in.</summary>
    /// <param name="counter">A counter of the pages.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsOfGroup(FunctionValue counter) => NameIn(counter.Arguments) == GroupPages;

    /// <summary>Counts what a page has again of the document.</summary>
    /// <param name="length">How long it is.</param>
    /// <param name="element">What it is.</param>
    /// <returns>Whether there is room for it.</returns>
    /// <exception cref="PdfLimitExceededException">The limit is reached, and the options ask for an exception.</exception>
    internal bool TakeAgain(long length, IElement element) => Take(length, element);

    /// <summary>Counts a name that is looked for.</summary>
    /// <param name="name">The name.</param>
    /// <param name="element">What looks for it.</param>
    /// <returns>Whether there is room for it.</returns>
    /// <exception cref="PdfLimitExceededException">The limit is reached, and the options ask for an exception.</exception>
    internal bool TakeName(string name, IElement element) => Take(CostOf(name), element);

    /// <summary>Gives whether a part of an element is there: it has some <c>content</c>, if only an empty one.</summary>
    /// <param name="style">The style of the part.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsAsked(ComputedStyle style) => style.Content.Content is not KeywordValue { Keyword: Keyword.Normal or Keyword.None };

    /// <summary>Makes and changes the counters an element says, or a part of one, before what is in it is read (CSS Lists 3, section 4).</summary>
    /// <param name="style">Its style.</param>
    /// <param name="element">The element.</param>
    /// <param name="depth">How many elements are around it, or around the part.</param>
    /// <exception cref="PdfLimitExceededException">The limit is reached, and the options ask for an exception.</exception>
    internal void Count(ComputedStyle style, IElement element, int depth) => Count(style, element, depth, style.Box.Display == Keyword.ListItem ? ListItem : null);

    // The implied counter goes up by one where the style says nothing of it; null where there is none.
    private void Count(ComputedStyle style, IElement element, int depth, string? implied)
    {
        foreach (var (name, value) in new CounterChanges(style.Content.CounterReset))
        {
            if (!Take(CounterLength + CostOf(name), element))
            {
                return;
            }

            scopes.Make(name, depth).Value = value;
        }

        foreach (var (name, value) in new CounterChanges(style.Content.CounterIncrement))
        {
            if (CounterOf(name, element, depth) is not { } counter)
            {
                return;
            }

            counter.Add(value);
            implied = name == implied ? null : implied;
        }

        if (implied is not null)
        {
            CounterOf(implied, element, depth)?.Add(1);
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
    internal void Leave(int depth) => scopes.Leave(depth);

    /// <summary>Starts the margins of a page: its counters change as it says, and the one of the pages by one where it says nothing of it (CSS Paged Media 3, section 6.1).</summary>
    /// <param name="page">The style of the page.</param>
    /// <param name="element">The root of the document.</param>
    /// <exception cref="PdfLimitExceededException">The limit is reached, and the options ask for an exception.</exception>
    internal void StartPage(ComputedStyle page, IElement element)
    {
        _leftOfPage = PageAllowance;
        scopes.Quotes = 0;
        Leave(0);
        Count(page, element, 0, Page);
    }

    /// <summary>Gives the text of a counter of the page, for what is not in its margins.</summary>
    /// <param name="counter">What is asked for: <c>counter()</c> or <c>counters()</c>.</param>
    /// <param name="element">The root of the document.</param>
    /// <returns>The text.</returns>
    internal string TextOfPage(FunctionValue counter, IElement element)
    {
        WriteCounter(counter.Arguments, element, 0);

        return TakeText();
    }

    /// <summary>Gives the strings that an element sets, as far as they are known before what is in it is read (CSS GCPM 3, section 1.1.1).</summary>
    /// <param name="style">Its style.</param>
    /// <param name="source">The element.</param>
    /// <param name="depth">How many elements are around what is in it.</param>
    /// <returns>The strings, where a <c>content()</c> is left for <see cref="Complete"/>.</returns>
    /// <exception cref="PdfLimitExceededException">The limit is reached, and the options ask for an exception.</exception>
    internal List<NamedString> StringsOf(ComputedStyle style, BoxSource source, int depth)
    {
        List<NamedString> strings = [];
        ReadOnlySpan<StyleValue> sets = style.Content.StringSet switch
        {
            KeywordValue => [],
            ListValue { Separator: ListSeparator.Comma } all => all.Items,
            var one => new[] { one },
        };

        foreach (var set in sets)
        {
            var items = ((ListValue)set).Items;
            var name = ((IdentValue)items[0]).Name;

            if (!Take(CounterLength + CostOf(name), source.Element))
            {
                break;
            }

            List<StringPart> parts = [];

            foreach (var item in items[1..])
            {
                if (item is FunctionValue { Name: Keyword.Content } content)
                {
                    AddText(parts);

                    // Counted here: a part that is not there has no text to count, however often it is asked for.
                    if (Take(1, source.Element))
                    {
                        parts.Add(content);
                    }
                }
                else if (PageCounterIn(item) is { } counter)
                {
                    AddText(parts);

                    if (Take(1, source.Element))
                    {
                        parts.Add(counter);
                    }
                }
                else
                {
                    Say(item, style, source, source.Language, depth);
                }
            }

            AddText(parts);
            strings.Add(new NamedString(name) { Parts = parts });
        }

        return strings;
    }

    /// <summary>Puts what an element holds in the strings it sets.</summary>
    /// <param name="strings">The strings.</param>
    /// <param name="text">The text of the element, asked for where a string has it, with its length.</param>
    /// <param name="parts">The text of its parts.</param>
    /// <param name="element">The element.</param>
    /// <exception cref="PdfLimitExceededException">The limit is reached, and the options ask for an exception.</exception>
    internal void Complete(List<NamedString> strings, (int Length, Func<string> Read) text, Dictionary<CssPseudoElement, List<StringPart>> parts, IElement element)
    {
        string? read = null;

        foreach (var named in strings)
        {
            if (!named.Parts.Any(static part => part is FunctionValue { Name: Keyword.Content }))
            {
                continue;
            }

            List<StringPart> all = [];

            foreach (var part in named.Parts)
            {
                if (part is not FunctionValue { Name: Keyword.Content, Arguments: var asked })
                {
                    all.Add(part);
                    continue;
                }

                var which = (asked as KeywordValue)?.Keyword ?? Keyword.Text;

                if (which is Keyword.Text or Keyword.FirstLetter)
                {
                    // Its white space is read whatever it comes to.
                    if (!Take(text.Length + 1L, element))
                    {
                        break;
                    }

                    read ??= ElementText.Collapse(text.Read()).Trim(' ');
                }

                switch (which)
                {
                    case Keyword.Text:
                        all.Add(read!);
                        break;

                    case Keyword.FirstLetter:
                        // What comes before the element is a part of its first line.
                        if (!Take(Of(CssPseudoElement.Before).Sum(static one => LettersOf(one).Length + 1L), element))
                        {
                            break;
                        }

                        var before = string.Concat(Of(CssPseudoElement.Before).Select(LettersOf)).TrimStart(' ');
                        all.Add(ElementText.FirstLetterOf(before.Length > 0 ? before : read).ToString());
                        break;

                    default:
                        foreach (var one in Of(which switch { Keyword.Before => CssPseudoElement.Before, Keyword.After => CssPseudoElement.After, _ => CssPseudoElement.Marker }))
                        {
                            if (Take(LettersOf(one).Length + 1L, element))
                            {
                                all.Add(one);
                            }
                        }

                        break;
                }
            }

            named.Parts = all;
        }

        List<StringPart> Of(CssPseudoElement part) => parts.GetValueOrDefault(part, []);
    }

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
                AddPageCounter(counter);
            }
            else if (item is FunctionValue { Name: Keyword.String, Arguments: var asked } && Running is not null)
            {
                // One with no value is counted too.
                if (!TakeName(NameIn(asked), source.Element))
                {
                    break;
                }

                foreach (var part in Running.StringOf(asked))
                {
                    switch (part)
                    {
                        case FunctionValue total:
                            AddPageCounter(total);
                            break;
                        case string text:
                            Append(text, source.Element);
                            break;
                        case null:
                            break;
                    }
                }
            }
            else
            {
                Say(item, style, source, language, depth);
            }
        }

        Flush(style, source, lines);

        void AddPageCounter(FunctionValue counter)
        {
            if (TypeOf(counter.Arguments) is not KeywordValue && Take(1, source.Element))
            {
                Flush(style, source, lines);

                if (Total is not null && !IsInRunning && IsOfGroup(counter))
                {
                    // What is before the group ends is laid out before its pages are counted, and no pass is made for it: nothing says it.
                    if (Total.IsFirstOfGroup())
                    {
                        Findings?.Record(
                            PdfDiagnosticSeverity.Warning,
                            PdfDiagnosticCode.CssValueUnsupported,
                            $"counter({GroupPages}) is for the margins of the pages, and for what runs there: in the text, it is left out.",
                            locate(source.Element));
                    }

                    return;
                }

                if (Total is not null && !IsInRunning && IsOfAllPages(counter))
                {
                    Total.Ask(() => locate(source.Element));
                    lines.Add(TextOf(StyleOf(counter.Arguments), Total.Count, source.Element), style, source);
                    Copy?.Add(counter);
                    return;
                }

                PageCounters++;
                var box = new PageCounterBox(styles.AnonymousIn(style), source, counter);
                lines.Add(Totals is null ? box : Totals.Reserve(box, this));
                Copy?.Add(counter);
            }
        }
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

    /// <summary>Gives the counter of the pages that is asked for, where its value is not known yet: in the margins of a page, that of the page is.</summary>
    private FunctionValue? PageCounterIn(StyleValue item) =>
        item is FunctionValue { Name: Keyword.Counter or Keyword.Counters } counter && (NameIn(counter.Arguments) is Pages or GroupPages || (Running is null && NameIn(counter.Arguments) is Page)) ? counter : null;

    /// <summary>Gives the letters of a part of a text that are known.</summary>
    private static string LettersOf(StringPart part) => part switch
    {
        string letters => letters,
        FunctionValue => string.Empty,
        null => string.Empty,
    };

    /// <summary>Gives the name a function is given first.</summary>
    /// <param name="arguments">What it is given.</param>
    /// <returns>The name.</returns>
    internal static string NameIn(StyleValue arguments) => ((IdentValue)(arguments is ListValue list ? list.Items[0] : arguments)).Name;

    private void Say(StyleValue item, ComputedStyle style, BoxSource source, string language, int depth)
    {
        if (item is FunctionValue { Name: Keyword.Counter or Keyword.Counters, Arguments: var arguments })
        {
            WriteCounter(arguments, source.Element, depth);
        }
        else
        {
            Append(TextOf(item, style, source.Element, language), source.Element);
        }
    }

    private void WriteCounter(StyleValue arguments, IElement element, int depth)
    {
        if (CounterOf(NameIn(arguments), element, depth) is not { } counter)
        {
            return;
        }

        if (TypeOf(arguments) is KeywordValue)
        {
            return;
        }

        var separator = arguments is ListValue { Items: [_, StringValue between, ..] } ? between.Text : null;
        var style = StyleOf(arguments);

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

    /// <summary>Gives how a counter is asked to be written: the name of a style, <c>symbols()</c>, or <c>none</c>; null where nothing is said of it.</summary>
    private static StyleValue? TypeOf(StyleValue arguments) => arguments is ListValue { Items: [_, .., not StringValue and var type] } ? type : null;

    /// <summary>Gives the style a counter is written in.</summary>
    /// <param name="arguments">What <c>counter()</c> or <c>counters()</c> is given, where it is not <c>none</c>.</param>
    /// <returns>The style.</returns>
    internal CounterStyle StyleOf(StyleValue arguments) => TypeOf(arguments) is { } type ? counters.Of(type) : counters.Of(CounterStyles.Decimal);

    /// <summary>Gives a number as a counter of a style is written.</summary>
    /// <param name="style">The style.</param>
    /// <param name="value">The number.</param>
    /// <param name="element">What asks for it.</param>
    /// <returns>The text; empty where there is no room for it.</returns>
    /// <exception cref="PdfLimitExceededException">The limit is reached, and the options ask for an exception.</exception>
    internal string TextOf(CounterStyle style, int value, IElement element)
    {
        WriteCounter(style, value, element);

        return TakeText();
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
        if (scopes.TryFind(name, out var counter))
        {
            return Take(CostOf(name), element) ? counter : null;
        }

        return Take(CounterLength + CostOf(name), element) ? scopes.Make(name, depth) : null;
    }

    /// <summary>Gives what it counts for to find a counter or an attribute: its name is read each time, and may be as long as a stylesheet. Even a short one takes the time of some characters.</summary>
    private static long CostOf(string name) => 8 + (name.Length / 16);

    private string TextOf(StyleValue item, ComputedStyle style, IElement element, string language) => item switch
    {
        StringValue text => text.Text,
        KeywordValue { Keyword: Keyword.OpenQuote } => Quote(style, language, scopes.Quotes++, side: 0),
        KeywordValue { Keyword: Keyword.NoOpenQuote } => Silent(scopes.Quotes++),
        KeywordValue { Keyword: Keyword.CloseQuote } when scopes.Quotes > 0 => Quote(style, language, --scopes.Quotes, side: 1),
        KeywordValue { Keyword: Keyword.NoCloseQuote } when scopes.Quotes > 0 => Silent(--scopes.Quotes),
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
        var text = TakeText();
        lines.Add(text, style, source);

        if (text.Length > 0)
        {
            Copy?.Add(text);
        }
    }

    private void AddText(List<StringPart> parts)
    {
        if (_text.Length > 0)
        {
            parts.Add(TakeText());
        }
    }

    private string TakeText()
    {
        var text = _text.ToString();
        _text.Clear();

        return text;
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

        var ofPage = Math.Min(length, _leftOfPage);
        _leftOfPage -= ofPage;
        _left -= length - ofPage;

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
