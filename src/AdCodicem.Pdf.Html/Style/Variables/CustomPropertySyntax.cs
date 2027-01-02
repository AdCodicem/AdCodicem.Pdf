using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>Reads the syntax an <c>@property</c> rule gives (CSS Properties and Values 1, section 5), a document's own small grammar.</summary>
internal static class CustomPropertySyntax
{
    /// <summary>The most alternatives a syntax has: a value is read as each in turn, for every element. There are but fifteen types to name, a few words with them,
    /// and no value that more than a few of them read to its end. A syntax of more is valid all the same: no stylesheet known has one, and what is said of the rule names the
    /// number.</summary>
    private const int MostComponents = 64;

    private static readonly Dictionary<string, GrammarNode> Types = new(StringComparer.Ordinal)
    {
        ["length"] = GrammarCompiler.Compile("<length>"),
        ["number"] = GrammarCompiler.Compile("<number>"),
        ["percentage"] = GrammarCompiler.Compile("<percentage>"),
        ["length-percentage"] = GrammarCompiler.Compile("<length-percentage>"),
        ["string"] = GrammarCompiler.Compile("<string>"),
        ["color"] = GrammarCompiler.Compile("<color>"),
        ["image"] = GrammarCompiler.Compile("<image>"),
        ["url"] = GrammarCompiler.Compile("<url>"),
        ["integer"] = GrammarCompiler.Compile("<integer>"),
        ["angle"] = GrammarCompiler.Compile("<angle>"),
        ["time"] = GrammarCompiler.Compile("<time>"),
        ["resolution"] = GrammarCompiler.Compile("<resolution>"),
        ["transform-function"] = GrammarCompiler.Compile("<transform-function>"),
        ["transform-list"] = GrammarCompiler.Compile("<transform-function>+"),
        ["custom-ident"] = GrammarCompiler.Compile("<custom-ident>"),
    };

    /// <summary>Reads a syntax.</summary>
    /// <param name="syntax">The text of the descriptor.</param>
    /// <param name="grammar">What it takes; null for <c>*</c>, which is anything.</param>
    /// <returns>Whether it is a syntax.</returns>
    internal static bool TryRead(string syntax, out GrammarNode? grammar)
    {
        grammar = null;
        using var tokens = CssTokenList.Read(syntax);
        var values = new CssComponentValues(tokens, 0, tokens.Count);
        var whole = values;

        if (whole.TryReadOnly(out var only) && only.Current.IsDelim('*'))
        {
            return true;
        }

        List<GrammarNode> nodes = [];
        HashSet<string> components = new(StringComparer.Ordinal);

        do
        {
            values.PassWhiteSpace();

            if (ReadComponent(ref values, out var component) is not { } node)
            {
                return false;
            }

            // Each may read the whole of a value before the next one does: the same is not asked twice.
            if (components.Add(component))
            {
                nodes.Add(node);
            }

            values.PassWhiteSpace();
        }
        while (PassDelimiter(ref values, '|'));

        grammar = nodes.Count == 1 ? nodes[0] : new ChoiceNode([.. nodes]);

        return values.IsEmpty && nodes.Count <= MostComponents;
    }

    /// <summary>Reads a value of a syntax.</summary>
    /// <param name="grammar">What the syntax takes.</param>
    /// <param name="text">The value, once its variables are put in it.</param>
    /// <param name="source">What the addresses in it are relative to.</param>
    /// <param name="reader">What reads it.</param>
    /// <returns>The value; null where the syntax does not take it.</returns>
    internal static StyleValue? ReadValue(GrammarNode grammar, string text, string source, ValueReader reader)
    {
        using var tokens = CssTokenList.Read(text);
        reader.Start(new CssComponentValues(tokens, 0, tokens.Count), source);

        return reader.ReadWhole(grammar);
    }

    /// <summary>Gives a value as what its property's name stands for.</summary>
    /// <param name="value">The value, computed.</param>
    /// <param name="weight">What it weighed as it was written.</param>
    /// <param name="source">What the addresses in it are relative to.</param>
    /// <returns>The text.</returns>
    internal static CustomPropertyValue ToText(StyleValue value, int weight, string source)
    {
        var text = value.ToString();

        return new CustomPropertyValue(text, Math.Max(weight, text.Length / 4), source);
    }

    /// <summary>
    /// Reads an alternative, and gives what is the same of those that take the same: its name, and its sign and whether it is a type beside a character no name
    /// has, for an escape puts any other in one.
    /// </summary>
    private static GrammarNode? ReadComponent(ref CssComponentValues values, out string component)
    {
        GrammarNode? node;
        var isList = false;
        component = string.Empty;

        if (PassDelimiter(ref values, '<'))
        {
            if (values.Kind != CssTokenKind.Ident || !Types.TryGetValue(values.Tokens.ValueOf(values.Current), out node))
            {
                return null;
            }

            component = $"\0{values.Tokens.ValueOf(values.Current)}";
            isList = values.Tokens.ValueIs(values.Current, "transform-list");
            values.Pass();

            if (!PassDelimiter(ref values, '>'))
            {
                return null;
            }
        }
        else if (values.Kind == CssTokenKind.Ident && !IsReserved(values.Tokens, values.Current))
        {
            component = values.Tokens.ValueOf(values.Current);
            node = new NameNode(component);
            values.Pass();
        }
        else
        {
            return null;
        }

        if (isList)
        {
            return node;
        }

        var hasCommas = false;

        if (!PassDelimiter(ref values, '+') && !(hasCommas = PassDelimiter(ref values, '#')))
        {
            return node;
        }

        component += hasCommas ? "\0#" : "\0+";

        return new RepeatNode(node, 1, int.MaxValue, hasCommas);
    }

    private static bool IsReserved(CssTokenList tokens, in CssToken token) =>
        Keywords.TryFind(tokens, token, out var keyword) && (keyword == Keyword.Default || WideValue.Of(keyword) is not null);

    private static bool PassDelimiter(ref CssComponentValues values, char delimiter)
    {
        if (values.IsEmpty || !values.Current.IsDelim(delimiter))
        {
            return false;
        }

        values.Pass();

        return true;
    }
}
