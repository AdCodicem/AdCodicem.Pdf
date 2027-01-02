using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// Gives whether selectors match the elements of a document, from the right to the left: what the element itself is asked is read first,
/// and its ancestors and siblings only where it may match.
/// </summary>
/// <remarks>
/// <para>
/// Every element read but the one asked about is a step, of which there is a greatest count for a document
/// (<see cref="PdfRenderLimits.MaxSelectorMatchingSteps"/>): a few selectors and a long document can ask more than any time allows, as
/// <c>a:has(b ~ c)</c> where no <c>c</c> is. What costs less is counted in parts of a step. Once they are all taken, a selector with a
/// combinator or with others in it matches nothing, and the others match as before until they have taken as many again: thousands of rules asked of each of a
/// million elements are too many as well.
/// </para>
/// <para>
/// A selector's compounds are matched without going back over every choice. The nearest ancestor that matches one leaves the most ancestors
/// to those on its left, and so does the nearest sibling for siblings; so a choice is taken again only where it was not the nearest that
/// failed: a parent or the sibling just before.
/// </para>
/// </remarks>
internal sealed class CssSelectorMatcher
{
    private const int Step = CssSteps.Step;
    private const int Trial = CssSteps.Trial;

    private const sbyte Unknown = 0;
    private const sbyte Yes = 1;
    private const sbyte No = -1;

    /// <summary>The index of no compound: that of what a relative selector is from is -1.</summary>
    private const int NoChoice = -2;

    private readonly ElementTree _tree;
    private readonly CssSelectors _selectors;
    private readonly CssSteps _steps;
    private readonly sbyte[]?[] _seen;
    private readonly int[]?[] _places;
    private bool _isInHas;
    private int _asked = -1;

    /// <summary>Whether what other sections have would have been looked at, were it there, for the selector asked about.</summary>
    private bool _isApproximated;

    /// <summary>The selectors it was reported of.</summary>
    private HashSet<int>? _approximated;

    /// <summary>Makes a matcher for a document and the selectors of its stylesheets, all parsed.</summary>
    /// <param name="tree">The document.</param>
    /// <param name="selectors">The selectors.</param>
    /// <param name="maxSteps">How many steps matching may take in all (<see cref="PdfRenderLimits.MaxSelectorMatchingSteps"/>).</param>
    /// <param name="report">Receives that it was reached.</param>
    internal CssSelectorMatcher(ElementTree tree, CssSelectors selectors, int maxSteps, ICssReport report)
        : this(tree, selectors, new CssSteps(maxSteps, report))
    {
    }

    /// <summary>Makes a matcher for a document and the selectors of its stylesheets, all parsed.</summary>
    /// <param name="tree">The document.</param>
    /// <param name="selectors">The selectors.</param>
    /// <param name="steps">The steps there are, which what is done with the matches may take too.</param>
    internal CssSelectorMatcher(ElementTree tree, CssSelectors selectors, CssSteps steps)
    {
        _tree = tree;
        _selectors = selectors;
        _steps = steps;
        _seen = new sbyte[]?[selectors.MemoryCount];
        _places = new int[]?[2 * selectors.MemoryCount];
    }

    /// <summary>Gets the document.</summary>
    internal ElementTree Tree => _tree;

    /// <summary>Gets whether nothing matches any more: the steps were all taken, and as many again.</summary>
    internal bool IsSpent => _steps.IsSpent;

    /// <summary>Gives whether a selector matches an element, or the element it is of a part of.</summary>
    /// <param name="selector">The index of the selector.</param>
    /// <param name="element">The index of the element.</param>
    /// <returns>Whether it does.</returns>
    internal bool Matches(int selector, int element)
    {
        (_asked, _isApproximated) = (selector, false);
        var matches = _steps.TrySpendOwn(Trial) && Matches(_selectors[selector], element, anchor: -1);

        TryReport();

        if (_isApproximated && (_approximated ??= new HashSet<int>(SeededComparer.Instance)).Add(selector))
        {
            var (source, line, column) = _selectors.PositionOf(_selectors[selector]);
            _steps.ReportApproximated(source, line, column);
        }

        return matches;
    }

    /// <summary>Reports that the steps were all taken, where that is to be said, at the last selector asked about.</summary>
    /// <returns>Whether nothing is left to say: false where no selector was asked about yet.</returns>
    internal bool TryReport()
    {
        if (!_steps.IsToReport)
        {
            return true;
        }

        if (_asked < 0)
        {
            return false;
        }

        var (source, line, column) = _selectors.PositionOf(_selectors[_asked]);
        _steps.Report(source, line, column);

        return true;
    }

    /// <summary>Counts a match that is kept, to be put in order and looked up with the others of its element.</summary>
    internal void CountMatch() => _steps.TrySpendOwn(Step);

    /// <summary>Gives whether a selector matches an element, seen from another where it is relative.</summary>
    /// <param name="selector">The selector.</param>
    /// <param name="element">The element.</param>
    /// <param name="anchor">The element <c>:has()</c> is asked of, or -1.</param>
    private bool Matches(in CssSelector selector, int element, int anchor)
    {
        if (!_tree[element].Ancestors.MayHave(selector.Ancestors))
        {
            return false;
        }

        var compounds = _selectors.CompoundsOf(selector);

        return MatchesCompound(compounds[^1], element)
            && ((compounds.Length == 1 && anchor < 0) || MatchesLeft(compounds, element, anchor));
    }

    /// <summary>
    /// Gives whether what is left of the last compound matches elements around the one it matches. A relative selector has one compound
    /// more on its left, which only the anchor matches.
    /// </summary>
    private bool MatchesLeft(ReadOnlySpan<CssCompoundSelector> compounds, int element, int anchor)
    {
        var first = anchor < 0 ? 0 : -1;
        var index = compounds.Length - 1;

        // Where to go on from when a compound fails that has no other element to try: the last choice of an ancestor, and since it, of a sibling.
        var (ancestorIndex, ancestor) = (NoChoice, -1);
        var (siblingIndex, sibling) = (NoChoice, -1);

        while (index > first)
        {
            var combinator = compounds[index].Combinator;
            var isUp = combinator is CssCombinator.Descendant or CssCombinator.Child;
            element = isUp ? _tree[element].Parent : PreviousOf(element);
            index--;

            if (isUp)
            {
                siblingIndex = NoChoice;
            }

            if (combinator == CssCombinator.Descendant)
            {
                (ancestorIndex, ancestor) = (index, element);
            }
            else if (combinator == CssCombinator.LaterSibling)
            {
                (siblingIndex, sibling) = (index, element);
            }

            while (true)
            {
                // Nothing before the anchor is seen from it.
                var isOutside = element < Math.Max(anchor, 0);

                if (!isOutside)
                {
                    if (!_steps.TrySpend(Step))
                    {
                        return false;
                    }

                    if (index < 0 ? element == anchor : MatchesCompound(compounds[index], element))
                    {
                        break;
                    }
                }

                // A sibling with no more before it fails all that is left of the last ancestor, as does an ancestor for the whole.
                if (siblingIndex != NoChoice && !(isOutside && siblingIndex == index))
                {
                    sibling = PreviousOf(sibling);
                    (index, element) = (siblingIndex, sibling);
                }
                else if (ancestorIndex != NoChoice && !(isOutside && ancestorIndex == index))
                {
                    ancestor = _tree[ancestor].Parent;
                    (index, element) = (ancestorIndex, ancestor);
                    siblingIndex = NoChoice;
                }
                else
                {
                    return false;
                }
            }
        }

        return true;
    }

    private bool MatchesCompound(in CssCompoundSelector compound, int index)
    {
        ref readonly var element = ref _tree[index];
        var simples = _selectors.SimplesOf(compound);

        if (!_steps.TrySpendOwn((long)simples.Length * Trial))
        {
            return false;
        }

        foreach (ref readonly var simple in simples)
        {
            if (!Matches(simple, element, index))
            {
                return false;
            }
        }

        return true;
    }

    private bool Matches(in CssSimpleSelector simple, in CssElement element, int index) => simple.Kind switch
    {
        CssSimpleKind.Type => element.Name == (element.IsHtml ? simple.LowercaseName : simple.Name),
        CssSimpleKind.Namespace => element.Namespace == simple.Namespace,
        CssSimpleKind.Id => element.Id == NameIn(simple),
        CssSimpleKind.Class => _tree.ClassesOf(element).BinarySearch(NameIn(simple)) >= 0,
        CssSimpleKind.Attribute => MatchesAttribute(simple, element),
        CssSimpleKind.Root => element.Parent < 0,
        CssSimpleKind.Empty => IsEmpty(element, index),
        CssSimpleKind.NthChild => HasPlace(simple, element, index),
        CssSimpleKind.NthLastChild => HasPlace(simple, element, index),
        CssSimpleKind.NthOfType => HasPlace(simple, element, index),
        CssSimpleKind.NthLastOfType => HasPlace(simple, element, index),
        CssSimpleKind.Is => MatchesAny(simple, index),
        CssSimpleKind.Not => !MatchesAny(simple, index) && _steps.HasSome,
        CssSimpleKind.Has => Has(simple, index),
        CssSimpleKind.Language => MatchesLanguage(simple, element),
        CssSimpleKind.Direction => _tree.Directions.IsRightToLeft(index) == (simple.Value != 0),
        CssSimpleKind.State => (_tree.States[index] & simple.State) != 0,
        _ => false,
    };

    /// <summary>Gives the name of an id or a class as the document compares it.</summary>
    private int NameIn(in CssSimpleSelector simple) => _tree.IsQuirky ? simple.LowercaseName : simple.Name;

    /// <summary>Gives whether an element has nothing in it, and notes where it is the body, which has what the other sections have.</summary>
    private bool IsEmpty(in CssElement element, int index)
    {
        _isApproximated |= !element.HasContent && index == _tree.SharedBody;

        return !element.HasContent;
    }

    /// <summary>Gives whether an element has a place among its siblings, and notes where those of other sections would have given another answer.</summary>
    private bool HasPlace(in CssSimpleSelector simple, in CssElement element, int index)
    {
        var fromEnd = simple.Kind is CssSimpleKind.NthLastChild or CssSimpleKind.NthLastOfType;
        var place = simple.Kind is CssSimpleKind.NthOfType or CssSimpleKind.NthLastOfType ? _tree.TypePlaceOf(index, fromEnd)
            : simple.ListCount > 0 ? PlaceAmong(simple, index)
            : fromEnd ? SiblingCountOf(element) - element.Place + 1
            : element.Place;

        if (place <= 0)
        {
            return false;
        }

        var isIncluded = simple.Nth.Includes(place);

        // Its place is at least the one it has here, and may be any after it.
        if (IsInSharedBody(element) && (fromEnd || _tree.IsFollowing))
        {
            _isApproximated |= isIncluded ? simple.Nth.Step != 1 : simple.Nth.HasSomeFrom(place);
        }

        return isIncluded;
    }

    /// <summary>Gives whether an element is right in a body that other sections have children of: the root is in none.</summary>
    private bool IsInSharedBody(in CssElement element) => element.Parent >= 0 && element.Parent == _tree.SharedBody;

    /// <summary>Gives the sibling before an element, or -1; notes where one may be in the section before.</summary>
    private int PreviousOf(int element)
    {
        ref readonly var from = ref _tree[element];
        _isApproximated |= from.Previous < 0 && _tree.IsFollowing && IsInSharedBody(from);

        return from.Previous;
    }

    private int SiblingCountOf(in CssElement element) => element.Parent < 0 ? 1 : _tree[element.Parent].ChildCount;

    /// <summary>Gives whether a selector of a list matches an element, each being a step. Every recursion over the selectors within others comes through here.</summary>
    private bool MatchesAny(in CssSimpleSelector simple, int element) =>
        OwnStack.IsNeeded ? MatchesAnyOnOwnStack(simple, element) : MatchesAnyHere(simple, element);

    private bool MatchesAnyOnOwnStack(CssSimpleSelector simple, int element) => OwnStack.Call(() => MatchesAnyHere(simple, element));

    private bool MatchesAnyHere(in CssSimpleSelector simple, int element)
    {
        foreach (var selector in _selectors.ListOf(simple))
        {
            if (!_steps.TrySpend(Step))
            {
                return false;
            }

            if (Matches(_selectors[selector], element, anchor: -1))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gives the place of an element among those of its parent a list matches, which is less than 1 where it does not match it. Every one of them is given its place at the first
    /// question, or each would count those before it.
    /// </summary>
    private int PlaceAmong(in CssSimpleSelector simple, int index)
    {
        // Those of a parent are only half counted where the steps ran out among them.
        if (!_steps.HasSome)
        {
            return 0;
        }

        // A :has() in the list is not the same within another, nor then the places.
        ref var kept = ref _places[(2 * simple.Value) + (_isInHas ? 1 : 0)];

        if (kept is not { } places)
        {
            if (!_steps.TrySpend((long)_tree.Count * Step))
            {
                return 0;
            }

            places = kept = new int[_tree.Count];
        }

        if (places[index] == 0)
        {
            var fromEnd = simple.Kind == CssSimpleKind.NthLastChild;
            var parent = _tree[index].Parent;
            var place = 0;

            for (var sibling = parent < 0 ? index : parent + 1; sibling >= 0; sibling = _tree[sibling].Next)
            {
                // What is not among them is at the place of the one before, as less than none.
                places[sibling] = MatchesAny(simple, sibling) ? ++place : -1;
            }

            if (!_steps.HasSome)
            {
                return 0;
            }

            for (var sibling = parent < 0 ? index : parent + 1; fromEnd && sibling >= 0; sibling = _tree[sibling].Next)
            {
                places[sibling] = places[sibling] < 0 ? -1 : place - places[sibling] + 1;
            }
        }

        return places[index];
    }

    private bool MatchesAttribute(in CssSimpleSelector simple, in CssElement element)
    {
        var name = element.IsHtml ? simple.LowercaseName : simple.Name;
        var names = _tree.AttributesOf(element);

        if (!_steps.TrySpendOwn(names.Length))
        {
            return false;
        }

        for (var i = 0; i < names.Length; i++)
        {
            // One in a namespace has the complement of its name's number.
            var isNamed = simple.Namespace == CssNames.None ? names[i] == name
                : names[i] == ~name ? simple.Namespace == CssSimpleSelector.AnyNamespace || element.Source.Attributes[i]!.NamespaceUri == _selectors.Names[simple.Namespace]
                : names[i] == name && simple.Namespace == CssSimpleSelector.AnyNamespace;

            if (isNamed && (simple.Operator == CssAttributeOperator.Exists || MatchesValue(simple, element.Source.Attributes[i]!.Value, element.IsHtml)))
            {
                return true;
            }
        }

        return false;
    }

    private bool MatchesValue(in CssSimpleSelector simple, ReadOnlySpan<char> value, bool isHtml)
    {
        ReadOnlySpan<char> asked = _selectors.ValueOf(simple.Value);
        var ignoresCase = simple.Case == CssAttributeCase.Insensitive || (simple.Case == CssAttributeCase.InsensitiveInHtml && isHtml);

        // Looking for a text anywhere in another takes the product of their lengths at worst, and going from word to word more than comparing;
        // the others read no more than the text asked, in a value that may be the whole of an image.
        var cost = simple.Operator switch
        {
            CssAttributeOperator.Substring => (long)value.Length * asked.Length,
            CssAttributeOperator.Includes => (long)value.Length * Trial,
            _ => Math.Min(value.Length, asked.Length),
        };

        return _steps.TrySpendOwn(cost) && simple.Operator switch
        {
            CssAttributeOperator.Equals => CssText.AreEqual(value, asked, ignoresCase),
            CssAttributeOperator.Includes => CssText.HasWord(value, asked, ignoresCase),
            CssAttributeOperator.DashMatch => CssText.StartsWith(value, asked, ignoresCase) && (value.Length == asked.Length || value[asked.Length] == '-'),
            CssAttributeOperator.Prefix => CssText.StartsWith(value, asked, ignoresCase),
            CssAttributeOperator.Suffix => value.Length >= asked.Length && CssText.AreEqual(value[^asked.Length..], asked, ignoresCase),
            _ => CssText.Has(value, asked, ignoresCase),
        };
    }

    private bool MatchesLanguage(in CssSimpleSelector simple, in CssElement element)
    {
        var language = _selectors.Names[element.Language];

        foreach (var range in _selectors.ListOf(simple))
        {
            var asked = _selectors.ValueOf(range);

            if (!_steps.TrySpendOwn(language.Length + asked.Length + Trial))
            {
                return false;
            }

            if (CssText.IsInLanguage(language, asked))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gives whether <c>:has()</c> is true of an element. None is within another: it is not written, and where <c>&amp;</c> brings one it is true of nothing,
    /// as browsers have it.
    /// </summary>
    private bool Has(in CssSimpleSelector simple, int element)
    {
        if (_isInHas)
        {
            return false;
        }

        foreach (var index in _selectors.ListOf(simple))
        {
            if (!_steps.TrySpend(Step))
            {
                return false;
            }

            if (Has(_selectors[index], element))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gives whether a relative selector matches an element seen from another, and remembers the answer.</summary>
    private bool Has(in CssSelector selector, int anchor)
    {
        if (_seen[selector.Memory] is not { } seen)
        {
            // A quarter of a place's memory costs a quarter of it.
            if (!_steps.TrySpend((long)_tree.Count * Step / sizeof(int)))
            {
                return false;
            }

            seen = _seen[selector.Memory] = new sbyte[_tree.Count];
        }

        if (seen[anchor] == Unknown)
        {
            _isInHas = true;
            var found = Find(selector, seen, anchor);
            _isInHas = false;
            Remember(selector, seen, anchor, found);

            // What is in the body, or after one of its children, may be in the sections after.
            var compounds = _selectors.CompoundsOf(selector);
            var isIn = compounds[0].Combinator is CssCombinator.Descendant or CssCombinator.Child;
            var isNextHere = compounds is [{ Combinator: CssCombinator.NextSibling }] && _tree[anchor].Next >= 0;
            var isBeforeBody = compounds.Length > 1 && _tree[anchor].Parent == 0 && anchor < _tree.SharedBody;
            _isApproximated |= found < 0 && !isNextHere && (isIn ? _tree.IsAroundSharedBody(anchor) : isBeforeBody || IsInSharedBody(_tree[anchor]));
        }

        return seen[anchor] == Yes;
    }

    /// <summary>Finds the first element a relative selector matches seen from another, or gives -1.</summary>
    private int Find(in CssSelector selector, sbyte[] seen, int anchor)
    {
        ref readonly var element = ref _tree[anchor];
        var compounds = _selectors.CompoundsOf(selector);
        var combinator = compounds[0].Combinator;
        var isIn = combinator is CssCombinator.Descendant or CssCombinator.Child;
        var isOne = compounds.Length == 1;
        var candidate = isIn ? anchor + 1 : element.Next;
        var end = isIn ? element.End : element.Parent < 0 ? 0 : _tree[element.Parent].End;

        // A selector of one compound names its elements: children, or siblings. Any other may match all that is in them.
        var goesDeep = !isOne || combinator == CssCombinator.Descendant;

        while (candidate >= 0 && candidate < end)
        {
            if (!_steps.TrySpend(Step))
            {
                return -1;
            }

            if (goesDeep ? Matches(selector, candidate, anchor) : MatchesCompound(compounds[0], candidate))
            {
                return candidate;
            }

            // Where one compound was looked for in an element and not found, it is not looked for there again.
            candidate = goesDeep ? (isOne && seen[candidate] == No ? _tree[candidate].End : candidate + 1) : combinator == CssCombinator.NextSibling ? -1 : _tree[candidate].Next;
        }

        return -1;
    }

    /// <summary>
    /// Remembers an answer, and those that follow from it: what is in an element is in all it is in, and what none of its descendants is,
    /// none of theirs is. So a document is gone through once for a selector of one compound, or nearly, rather than once for each of its elements,
    /// in whatever order they are asked; for one of more, that is so where an element is asked before those in it.
    /// </summary>
    private void Remember(in CssSelector selector, sbyte[] seen, int anchor, int found)
    {
        var compounds = _selectors.CompoundsOf(selector);

        if (compounds[0].Combinator == CssCombinator.Descendant)
        {
            if (found < 0)
            {
                seen.AsSpan(anchor, _tree[anchor].End - anchor).Fill(No);
                return;
            }

            // Of one compound, what was found is in every element between; of more, only the anchor and what is around it are known to see it all.
            for (var above = compounds.Length == 1 ? _tree[found].Parent : anchor; above >= 0 && seen[above] != Yes; above = _tree[above].Parent)
            {
                seen[above] = Yes;
            }

            return;
        }

        seen[anchor] = found < 0 ? No : Yes;

        if (compounds.Length == 1 && compounds[0].Combinator == CssCombinator.LaterSibling)
        {
            // To the one found, or to the last, after which there is none as there is none found.
            for (var next = _tree[anchor].Next; next != found && seen[next] == Unknown; next = _tree[next].Next)
            {
                seen[next] = seen[anchor];
            }
        }
    }
}
