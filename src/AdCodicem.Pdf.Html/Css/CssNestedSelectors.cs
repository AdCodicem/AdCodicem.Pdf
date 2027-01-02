namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// Reads the selectors of style rules, each after those of the rule it is nested in, once however many rules are made of it. Where those of a
/// rule do not read, it is dropped with all that is nested in it, which is said once.
/// </summary>
/// <param name="parser">The parser of the stylesheet.</param>
internal sealed class CssNestedSelectors(CssSelectorParser parser)
{
    /// <summary>What was read last at each depth, null for what does not read: a rule is asked for after those around it, and never once the next beside it was.</summary>
    private readonly ChunkedList<(CssRuleSelectors Rule, CssSelectorList? List)> _read = ChunkedList<(CssRuleSelectors Rule, CssSelectorList? List)>.Owned();
    private readonly Stack<CssRuleSelectors> _pending = new();

    /// <summary>Reads the selectors of a rule, and before them those around it that were not.</summary>
    /// <param name="rule">The selectors as they are written.</param>
    /// <param name="list">The selectors.</param>
    /// <returns>Whether they read, and all those around them: the rule is to be dropped otherwise.</returns>
    internal bool TryRead(CssRuleSelectors rule, out CssSelectorList list)
    {
        // A stylesheet chooses how many rules are within each other.
        for (var asked = rule; asked is not null && !IsRead(asked); asked = asked.Parent)
        {
            _pending.Push(asked);
        }

        while (_pending.TryPop(out var next))
        {
            var around = next.Parent is { } parent ? _read[parent.Depth].List : null;
            (CssRuleSelectors, CssSelectorList?) read = (next, (next.Parent is null || around is not null) && parser.TryParse(next.Tree, next.Values, around, out var parsed) ? parsed : null);

            if (next.Depth == _read.Count)
            {
                _read.Add(read);
            }
            else
            {
                _read[next.Depth] = read;
            }
        }

        var found = _read[rule.Depth].List;
        list = found.GetValueOrDefault();

        return found is not null;
    }

    private bool IsRead(CssRuleSelectors rule) => rule.Depth < _read.Count && ReferenceEquals(_read[rule.Depth].Rule, rule);
}
