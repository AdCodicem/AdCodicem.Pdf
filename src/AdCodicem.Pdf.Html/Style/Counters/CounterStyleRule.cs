using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>What an <c>@counter-style</c> rule says (CSS Counter Styles 3, section 3).</summary>
/// <param name="Name">The name it gives the style, in lowercase where the specification has a style of that name.</param>
/// <param name="Details">What it says beside its system.</param>
internal closed record CounterStyleRule(string Name, CounterStyleDetails Details)
{
    private static readonly GrammarNode System = GrammarCompiler.Compile("<counter-system>");
    private static readonly GrammarNode Symbols = GrammarCompiler.Compile("<counter-symbol>+");
    private static readonly GrammarNode WeightedSymbols = GrammarCompiler.Compile("<counter-weighted-symbol>#");
    private static readonly GrammarNode Sign = GrammarCompiler.Compile("<counter-symbol>{1,2}");
    private static readonly GrammarNode Symbol = GrammarCompiler.Compile("<counter-symbol>");
    private static readonly GrammarNode Ranges = GrammarCompiler.Compile("<counter-range>");
    private static readonly GrammarNode Pad = GrammarCompiler.Compile("<counter-weighted-symbol>");
    private static readonly GrammarNode StyleName = GrammarCompiler.Compile("<counter-style-name>");

    /// <summary>Reads a rule.</summary>
    /// <param name="tree">The stylesheet.</param>
    /// <param name="index">The index of the rule, an <c>@counter-style</c>.</param>
    /// <returns>What it says; null where it defines no style.</returns>
    internal static CounterStyleRule? Read(CssSyntaxTree tree, int index)
    {
        var tokens = tree.Tokens;
        var reader = new ValueReader();
        reader.Start(tree.ValueOf(tree[index]), tree.Source.Name);

        if (NameIn(Read(StyleName)) is not { } name || PredefinedCounterStyles.IsReserved(name))
        {
            return null;
        }

        StyleValue? system = null;
        string[]? symbols = null;
        WeightedSymbol[]? weighted = null;
        var details = new CounterStyleDetails();

        foreach (var item in tree.ItemsOf(index))
        {
            ref readonly var node = ref tree[item];

            if (node.Kind != CssNodeKind.Declaration)
            {
                continue;
            }

            ref readonly var descriptor = ref tree.NameOf(node);
            reader.Start(tree.ValueOf(node), tree.Source.Name);

            // Of a descriptor said twice, the last that is valid is the one.
            if (tokens.ValueIsKeyword(descriptor, "system"))
            {
                system = Read(System) ?? system;
            }
            else if (tokens.ValueIsKeyword(descriptor, "symbols"))
            {
                symbols = TextsIn(Read(Symbols)) ?? symbols;
            }
            else if (tokens.ValueIsKeyword(descriptor, "additive-symbols"))
            {
                weighted = WeightedIn(Read(WeightedSymbols)) ?? weighted;
            }
            else if (tokens.ValueIsKeyword(descriptor, "negative"))
            {
                details = TextsIn(Read(Sign)) is [var before, .. var after] ? details with { Sign = new CounterSign(before, string.Concat(after)) } : details;
            }
            else if (tokens.ValueIsKeyword(descriptor, "prefix"))
            {
                details = details with { Prefix = TextOf(Read(Symbol)) ?? details.Prefix };
            }
            else if (tokens.ValueIsKeyword(descriptor, "suffix"))
            {
                details = details with { Suffix = TextOf(Read(Symbol)) ?? details.Suffix };
            }
            else if (tokens.ValueIsKeyword(descriptor, "range"))
            {
                details = details with { Ranges = RangesIn(Read(Ranges)) ?? details.Ranges };
            }
            else if (tokens.ValueIsKeyword(descriptor, "pad"))
            {
                details = Read(Pad) is ListValue pad && WeightedOf(pad) is var (length, symbol) ? details with { Pad = new CounterPad(length, symbol) } : details;
            }
            else if (tokens.ValueIsKeyword(descriptor, "fallback"))
            {
                details = details with { Fallback = NameIn(Read(StyleName)) ?? details.Fallback };
            }
        }

        if (system is ListValue { Items: [KeywordValue { Keyword: Keyword.Extends }, IdentValue extended] })
        {
            return symbols is null && weighted is null ? new ExtendingCounterStyle(name, details, PredefinedCounterStyles.NameOf(extended.Name)) : null;
        }

        var (kind, first) = system switch
        {
            KeywordValue { Keyword: var alone } => (alone, 1),
            ListValue { Items: [_, NumberValue number] } => (Keyword.Fixed, (int)number.Number),
            _ => (Keyword.Symbolic, 1),
        };

        var made = kind == Keyword.Additive ? weighted is null ? null : new AdditiveSystem(weighted) : symbols is null ? null : SystemOf(kind, first, symbols);

        return made is null ? null : new OwnCounterStyle(name, details, made);

        // A style is the same for every element: nothing of it may depend on a font.
        StyleValue? Read(GrammarNode grammar) => reader.ReadWhole(grammar) is { IsComputed: true } value ? value : null;
    }

    /// <summary>Gives the system of a name.</summary>
    /// <param name="kind">Its name: any that takes symbols without weights.</param>
    /// <param name="first">The number the first symbol is of, where the system says it.</param>
    /// <param name="symbols">The symbols, one at least.</param>
    /// <returns>The system; null where it takes more symbols.</returns>
    internal static CounterSystem? SystemOf(Keyword kind, int first, string[] symbols) => kind switch
    {
        Keyword.Cyclic => new CyclicSystem(symbols),
        Keyword.Fixed => new FixedSystem(first, symbols),
        Keyword.Numeric => symbols.Length > 1 ? new NumericSystem(symbols) : null,
        Keyword.Alphabetic => symbols.Length > 1 ? new AlphabeticSystem(symbols) : null,
        _ => new SymbolicSystem(symbols),
    };

    private static string? NameIn(StyleValue? value) => value is IdentValue { Name: var name } ? PredefinedCounterStyles.NameOf(name) : null;

    private static string? TextOf(StyleValue? value) => value switch
    {
        StringValue { Text: var text } => text,
        IdentValue { Name: var name } => name,
        _ => null,
    };

    private static string[]? TextsIn(StyleValue? value) => value switch
    {
        null => null,
        ListValue list => [.. list.Items.ToArray().Select(item => TextOf(item)!)],
        _ => [TextOf(value)!],
    };

    /// <summary>Gives a weight and its symbol, which are in this order however they were written.</summary>
    private static WeightedSymbol WeightedOf(ListValue pair) => new((int)((NumberValue)pair.Items[0]).Number, TextOf(pair.Items[1])!);

    /// <summary>Gives symbols and their weights; null where these do not go down from one to the next.</summary>
    private static WeightedSymbol[]? WeightedIn(StyleValue? value)
    {
        if (value is not ListValue list)
        {
            return null;
        }

        var symbols = list.Separator == ListSeparator.Comma ? Array.ConvertAll(list.Items.ToArray(), item => WeightedOf((ListValue)item)) : [WeightedOf(list)];

        for (var index = 1; index < symbols.Length; index++)
        {
            if (symbols[index].Weight >= symbols[index - 1].Weight)
            {
                return null;
            }
        }

        return symbols;
    }

    /// <summary>Gives ranges, none for <c>auto</c>; null where one ends before it starts.</summary>
    private static CounterRange[]? RangesIn(StyleValue? value)
    {
        if (value is not ListValue list)
        {
            return value is null ? null : [];
        }

        List<CounterRange> ranges = [];

        foreach (var item in list.Separator == ListSeparator.Comma ? list.Items : [list])
        {
            var bounds = ((ListValue)item).Items;
            var range = new CounterRange(BoundOf(bounds[0], int.MinValue), BoundOf(bounds[1], int.MaxValue));

            if (range.Least > range.Most)
            {
                return null;
            }

            ranges.Add(range);
        }

        return CounterRange.Merge(ranges);

        static int BoundOf(StyleValue bound, int infinite) => bound is NumberValue number ? (int)number.Number : infinite;
    }
}

/// <summary>A rule that gives a style a system of its own.</summary>
/// <param name="Name">The name of the style.</param>
/// <param name="Details">What the rule says beside its system.</param>
/// <param name="System">The system.</param>
internal sealed record OwnCounterStyle(string Name, CounterStyleDetails Details, CounterSystem System) : CounterStyleRule(Name, Details);

/// <summary>A rule that gives a style what another has, but for what it says.</summary>
/// <param name="Name">The name of the style.</param>
/// <param name="Details">What the rule says.</param>
/// <param name="Extended">The name of the other.</param>
internal sealed record ExtendingCounterStyle(string Name, CounterStyleDetails Details, string Extended) : CounterStyleRule(Name, Details);
