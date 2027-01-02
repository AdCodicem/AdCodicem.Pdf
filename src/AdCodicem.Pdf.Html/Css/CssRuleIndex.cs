namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// The selectors of a document's rules by what the element they match must have: an id, else a class, else a type, else an attribute. An
/// element is asked only of those it may match, and of those that ask for none of these.
/// </summary>
/// <param name="selectors">The selectors.</param>
/// <param name="isQuirky">Whether the documents they are matched in are in quirks mode.</param>
internal sealed class CssRuleIndex(CssSelectors selectors, bool isQuirky)
{
    private const int None = -1;

    private readonly ChunkedList<(int Selector, int Rule, int Next)> _entries = ChunkedList<(int Selector, int Rule, int Next)>.Owned();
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
        var key = selectors.KeyOf(selectors[selector]);

        switch (key.Rarity)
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
    /// <param name="matcher">The matcher of the document the element is in.</param>
    /// <param name="element">The index of the element.</param>
    /// <param name="matches">Receives the matches, after those it has.</param>
    internal void Match(CssSelectorMatcher matcher, int element, List<CssMatch> matches)
    {
        if (!matcher.IsSpent && (selectors.Depth > OwnStack.MostShared || OwnStack.IsNeeded))
        {
            MatchOnOwnStack(matcher, element, matches);
        }
        else
        {
            MatchHere(matcher, element, matches);
        }
    }

    private void MatchOnOwnStack(CssSelectorMatcher matcher, int element, List<CssMatch> matches) => OwnStack.Call(() =>
    {
        MatchHere(matcher, element, matches);
        return true;
    });

    private void MatchHere(CssSelectorMatcher matcher, int element, List<CssMatch> matches)
    {
        var tree = matcher.Tree;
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
                matcher.CountMatch();
                matches.Add(new CssMatch(rule, matched.Specificity, matched.PseudoElement));
            }

            entry = next;
        }
    }

    /// <summary>Adds a selector under the name it asks an element for.</summary>
    private void Add(ref int[] firsts, in CssSimpleSelector key, int selector, int rule)
    {
        // Ids and classes are in lowercase in quirks mode. A type is under both its names: an element has one of them.
        var name = isQuirky ? key.LowercaseName : key.Name;

        if (firsts.Length <= Math.Max(key.Name, key.LowercaseName))
        {
            var length = firsts.Length;
            Array.Resize(ref firsts, Math.Max(selectors.Names.Count, 2 * length));
            firsts.AsSpan(length).Fill(None);
        }

        Add(ref firsts[name], selector, rule);

        if (key.Kind == CssSimpleKind.Type && key.LowercaseName != key.Name)
        {
            Add(ref firsts[isQuirky ? key.Name : key.LowercaseName], selector, rule);
        }
    }

    private void Add(ref int first, int selector, int rule) => first = _entries.Add((selector, rule, first));
}
