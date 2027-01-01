using System.Runtime.InteropServices;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>The style rules of an origin, over the elements of a document, or of a section of it.</summary>
internal sealed class StyleRules
{
    private const int Parts = (int)CssPseudoElement.FootnoteMarker + 1;

    private readonly StyleRuleTable _table;
    private readonly CssSelectorMatcher _matcher;

    /// <summary>Where the match of each part of an element with each group was last put.</summary>
    private readonly int[] _last;

    /// <summary>Gets ready to match rules.</summary>
    /// <param name="table">The rules.</param>
    /// <param name="tree">The elements.</param>
    /// <param name="maxSteps">How many steps matching them may take (<see cref="PdfRenderLimits.MaxSelectorMatchingSteps"/>).</param>
    /// <param name="report">Receives that these were taken.</param>
    internal StyleRules(StyleRuleTable table, ElementTree tree, int maxSteps, ICssReport report)
    {
        _table = table;
        _matcher = new CssSelectorMatcher(tree, table.Selectors, maxSteps, report);
        _last = new int[table.GroupCount * Parts];
    }

    /// <summary>Gets a rule.</summary>
    /// <param name="index">Its index, in order of appearance.</param>
    /// <returns>The rule.</returns>
    internal StyleRule this[int index] => _table[index];

    /// <summary>
    /// Finds the groups of rules that match an element, or a part of it: a group is the rules that have the same selectors, and a match names one in
    /// <see cref="CssMatch.Rule"/>.
    /// </summary>
    /// <param name="element">The element's index.</param>
    /// <param name="matches">
    /// Receives, in place of what it has, one match for each group and each part, with the most specific of the selectors that do: a rule may have a hundred
    /// thousand.
    /// </param>
    internal void Match(int element, List<CssMatch> matches)
    {
        matches.Clear();
        _table.Index.Match(_matcher, element, matches);

        var found = CollectionsMarshal.AsSpan(matches);
        var count = 0;

        foreach (var match in found)
        {
            ref var last = ref _last[(match.Rule * Parts) + (int)match.PseudoElement];

            // What it holds of another element is the place of another match, or of none.
            if (last < count && found[last].Rule == match.Rule && found[last].PseudoElement == match.PseudoElement)
            {
                if (match.Specificity.CompareTo(found[last].Specificity) > 0)
                {
                    found[last] = match;
                }

                continue;
            }

            last = count;
            found[count++] = match;
        }

        CollectionsMarshal.SetCount(matches, count);
    }

    /// <summary>Adds the rules of a group that matches.</summary>
    /// <param name="match">The match.</param>
    /// <param name="rules">Receives them.</param>
    internal void AddTo(in CssMatch match, List<MatchedRule> rules) => _table.AddTo(match.Rule, match.Specificity, rules);
}
