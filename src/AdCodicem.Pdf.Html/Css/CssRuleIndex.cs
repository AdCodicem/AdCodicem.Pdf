namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// The selectors of a document's rules by what the element they match must have: an id, else a class, else a type, else an attribute. An
/// element is asked only of those it may match, and of those that ask for none of these.
/// </summary>
/// <param name="selectors">The selectors.</param>
/// <param name="tree">The document.</param>
internal sealed class CssRuleIndex(CssSelectors selectors, ElementTree tree)
{
    private const int None = -1;

    private readonly List<(int Selector, int Rule, int Next)> _entries = [];
    private int[] _ids = [];
    private int[] _classes = [];
    private int[] _types = [];
    private int[] _attributes = [];
    private int _others = None;

    /// <summary>Adds a selector of a rule.</summary>
    /// <param name="selector">The index of the selector.</param>
    /// <param name="rule">The rule, which a match gives back.</param>
    internal void Add(int selector, int rule)
    {
        var compound = selectors.CompoundsOf(selectors[selector])[^1];
        var key = default(CssSimpleSelector);
        var rank = 0;

        foreach (ref readonly var simple in selectors.SimplesOf(compound))
        {
            // An attribute is under its name where that is its name on any element.
            var other = simple.Kind switch
            {
                CssSimpleKind.Id => 4,
                CssSimpleKind.Class => 3,
                CssSimpleKind.Type => 2,
                CssSimpleKind.Attribute when simple.Namespace == CssNames.None && simple.Name == simple.LowercaseName => 1,
                _ => 0,
            };

            if (other > rank)
            {
                (key, rank) = (simple, other);
            }
        }

        switch (rank)
        {
            case 4:
                Add(ref _ids, key, selector, rule);
                break;
            case 3:
                Add(ref _classes, key, selector, rule);
                break;
            case 2:
                Add(ref _types, key, selector, rule);
                break;
            case 1:
                Add(ref _attributes, key, selector, rule);
                break;
            default:
                Add(ref _others, selector, rule);
                break;
        }
    }

    /// <summary>Gives the rules that match an element or a part of it, once for each of their selectors that does, in no order that says anything.</summary>
    /// <param name="matcher">The matcher of the document.</param>
    /// <param name="element">The index of the element.</param>
    /// <param name="matches">Receives the matches, after those it has.</param>
    internal void Match(CssSelectorMatcher matcher, int element, List<CssMatch> matches)
    {
        ref readonly var asked = ref tree[element];
        Match(matcher, First(_ids, asked.Id), element, matches);
        var last = None;

        foreach (var name in tree.ClassesOf(asked))
        {
            // One written twice is there twice, one after the other.
            Match(matcher, name == last ? None : First(_classes, name), element, matches);
            last = name;
        }

        Match(matcher, First(_types, asked.Name), element, matches);

        if (_attributes.Length > 0)
        {
            foreach (var name in tree.AttributesOf(asked))
            {
                Match(matcher, name < 0 ? None : First(_attributes, name), element, matches);
            }
        }

        Match(matcher, _others, element, matches);
    }

    private static int First(int[] firsts, int name) => name < firsts.Length ? firsts[name] : None;

    private void Match(CssSelectorMatcher matcher, int entry, int element, List<CssMatch> matches)
    {
        while (entry != None && !matcher.IsSpent)
        {
            var (selector, rule, next) = _entries[entry];

            if (matcher.Matches(selector, element))
            {
                ref readonly var matched = ref selectors[selector];
                matches.Add(new CssMatch(rule, matched.Specificity, matched.PseudoElement));
            }

            entry = next;
        }
    }

    /// <summary>Adds a selector under the name it asks an element for.</summary>
    private void Add(ref int[] firsts, in CssSimpleSelector key, int selector, int rule)
    {
        // Ids and classes are in lowercase in quirks mode. A type is under both its names: an element has one of them.
        var name = tree.IsQuirky ? key.LowercaseName : key.Name;

        if (firsts.Length <= Math.Max(key.Name, key.LowercaseName))
        {
            var length = firsts.Length;
            Array.Resize(ref firsts, Math.Max(selectors.Names.Count, 2 * length));
            firsts.AsSpan(length).Fill(None);
        }

        Add(ref firsts[name], selector, rule);

        if (key.Kind == CssSimpleKind.Type && key.LowercaseName != key.Name)
        {
            Add(ref firsts[tree.IsQuirky ? key.Name : key.LowercaseName], selector, rule);
        }
    }

    private void Add(ref int first, int selector, int rule)
    {
        _entries.Add((selector, rule, first));
        first = _entries.Count - 1;
    }
}
