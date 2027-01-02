using System.Runtime.InteropServices;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>The style rules of an origin, read once for every part of a document: <see cref="StyleRules"/> finds those of its elements.</summary>
internal sealed class StyleRuleTable
{
    /// <summary>No rule, or no group.</summary>
    private const int None = -1;

    private readonly List<StyleRule> _rules;

    /// <summary>The first rule of each group, the rules that have the same selectors.</summary>
    private readonly List<int> _groups;

    private StyleRuleTable(CssSelectors selectors, bool isQuirky, int count) =>
        (Selectors, Index, _rules, _groups) = (selectors, new CssRuleIndex(selectors, isQuirky), new List<StyleRule>(count), []);

    /// <summary>Gets their selectors.</summary>
    internal CssSelectors Selectors { get; }

    /// <summary>Gets how many groups there are.</summary>
    internal int GroupCount => _groups.Count;

    /// <summary>Gets what finds the selectors an element may match, and the group of the rules that have each.</summary>
    internal CssRuleIndex Index { get; }

    /// <summary>Gets a rule.</summary>
    /// <param name="index">Its index, in order of appearance.</param>
    /// <returns>The rule.</returns>
    internal StyleRule this[int index] => _rules[index];

    /// <summary>Reads the rules of the document's stylesheets and of the options'.</summary>
    /// <param name="sheets">The stylesheets, whose layers are ranked; they may be disposed of then.</param>
    /// <param name="names">Receives the names of their selectors.</param>
    /// <param name="isQuirky">Whether the document is in quirks mode.</param>
    /// <param name="maxSelectorDepth">How many lists of selectors, and rules, may be within each other.</param>
    /// <param name="report">Receives what is not supported.</param>
    /// <param name="known">How many of the rules, the first, were read before for another part, and have nothing to tell again.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The rules.</returns>
    internal static StyleRuleTable Read(CssRuleSet sheets, CssNames names, bool isQuirky, int maxSelectorDepth, ICssReport report, int known, CancellationToken cancellationToken) =>
        Read(sheets, names, isQuirky, rule => CascadeLevels.OfLayer(rule.Layer.Rank), maxSelectorDepth, report, known, cancellationToken);

    /// <summary>Reads the rules of one of the engine's own stylesheets, which nothing a document has keeps from applying.</summary>
    /// <param name="css">The stylesheet, style rules alone.</param>
    /// <param name="names">Receives the names of its selectors.</param>
    /// <param name="isQuirky">Whether the document is in quirks mode.</param>
    /// <param name="level">Where it is in the cascade.</param>
    /// <returns>The rules.</returns>
    internal static StyleRuleTable ReadOwn(string css, CssNames names, bool isQuirky, CascadeLevel level)
    {
        var layers = new CssLayers();
        using var sheets = new CssRuleSet(layers);
        var sheet = CssParser.ParseStylesheet(css, new CssSource(nameof(AdCodicem)), SilentCssReport.Instance);
        sheets.Keep(sheet);

        foreach (var index in sheet.Roots)
        {
            if (sheet[index].Kind == CssNodeKind.QualifiedRule)
            {
                sheets.Styles.Add(new CssStyleRule(new CssRuleSelectors(sheet, index, parent: null), index + 1, sheet[index].End, layers.None));
            }
        }

        return Read(sheets, names, isQuirky, _ => level, PdfRenderLimits.Default.MaxSelectorDepth, SilentCssReport.Instance, known: 0, CancellationToken.None);
    }

    /// <summary>Gives whether a rule has a declaration.</summary>
    /// <param name="isIt">Says whether a declaration is it.</param>
    /// <returns>Whether one has.</returns>
    internal bool Declares(Predicate<StyleDeclaration> isIt) => _rules.Exists(rule => Array.Exists(rule.Block.Normal, isIt) || Array.Exists(rule.Block.Important, isIt));

    /// <summary>Adds the rules of a group.</summary>
    /// <param name="group">The group.</param>
    /// <param name="specificity">The specificity of the selector that matches.</param>
    /// <param name="rules">Receives them.</param>
    internal void AddTo(int group, CssSpecificity specificity, List<MatchedRule> rules)
    {
        for (var rule = _groups[group]; rule != None; rule = _rules[rule].Next)
        {
            rules.Add(new MatchedRule(rule, specificity));
        }
    }

    private static StyleRuleTable Read(CssRuleSet sheets, CssNames names, bool isQuirky, Func<CssStyleRule, CascadeLevel> levelOf, int maxSelectorDepth, ICssReport report, int known, CancellationToken cancellationToken)
    {
        var selectors = new CssSelectors(names);
        var namespaces = NamespacesOf(sheets, names);
        var table = new StyleRuleTable(selectors, isQuirky, sheets.Styles.Count);
        List<StyleDeclaration> declarations = [];

        // The last rule of each group, and its number: its selectors are read and indexed once, however many rules those nested in it cut it into.
        List<int> lasts = [];
        Dictionary<CssRuleSelectors, int> numbers = [];
        Dictionary<CssSyntaxTree, CssNestedSelectors> readers = [];
        var told = known > 0 ? SilentCssReport.Instance : report;
        var reader = new DeclarationReader(told, isQuirky);

        for (var index = 0; index < sheets.Styles.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rule = sheets.Styles[index];

            if (index == known && known > 0)
            {
                told = report;
                reader = new DeclarationReader(told, isQuirky);
                readers.Clear();
            }

            if (!numbers.TryGetValue(rule.Selectors, out var group))
            {
                ref var nested = ref CollectionsMarshal.GetValueRefOrAddDefault(readers, rule.Selectors.Tree, out _);
                nested ??= new CssNestedSelectors(new CssSelectorParser(selectors, namespaces.GetValueOrDefault(rule.Selectors.Tree) ?? new CssNamespaces(), maxSelectorDepth, told));
                group = nested.TryRead(rule.Selectors, out var list) ? table.AddGroup(list) : None;
                numbers.Add(rule.Selectors, group);

                if (group != None)
                {
                    lasts.Add(None);
                }
            }

            if (group == None)
            {
                continue;
            }

            declarations.Clear();
            reader.Read(rule.Selectors.Tree, rule.Declarations, declarations);

            if (declarations.Count > 0)
            {
                lasts[group] = table.Add(new StyleRule(DeclarationBlock.Of(declarations), levelOf(rule), Next: None), group, lasts[group]);
            }
        }

        return table;
    }

    private int AddGroup(CssSelectorList list)
    {
        foreach (var selector in Selectors.ListAt(list.Selectors))
        {
            Index.Add(selector, _groups.Count);
        }

        _groups.Add(None);

        return _groups.Count - 1;
    }

    private int Add(StyleRule rule, int group, int last)
    {
        if (last == None)
        {
            _groups[group] = _rules.Count;
        }
        else
        {
            _rules[last] = _rules[last] with { Next = _rules.Count };
        }

        _rules.Add(rule);

        return _rules.Count - 1;
    }

    /// <summary>Gives the namespaces each stylesheet declares, where it has any.</summary>
    private static Dictionary<CssSyntaxTree, CssNamespaces> NamespacesOf(CssRuleSet sheets, CssNames names)
    {
        Dictionary<CssSyntaxTree, CssNamespaces> found = [];

        foreach (var (sheet, node, _) in sheets.Descriptors)
        {
            if (sheet.Tokens.ValueIsKeyword(sheet.NameOf(sheet[node]), "namespace"))
            {
                ref var namespaces = ref CollectionsMarshal.GetValueRefOrAddDefault(found, sheet, out _);
                namespaces ??= new CssNamespaces();
                namespaces.TryDeclare(sheet, sheet[node], names);
            }
        }

        return found;
    }
}
