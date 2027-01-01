namespace AdCodicem.Pdf.Html.Style;

/// <summary>Keeps one of the groups that are equal: what the styles of a document weigh follows how many different ones there are, and not how many elements.</summary>
/// <remarks>It forgets them all once it has <see cref="MostKept"/> of one: then equal groups may be two, and those no style has any more are freed.</remarks>
internal sealed class StyleInterner
{
    /// <summary>How many groups, or other things made for the styles to share, are kept at most: far more than a stylesheet makes, and a small part of a document in which each element has its own.</summary>
    internal const int MostKept = 16_384;

    private readonly HashSet<StyleGroup>[] _groups = [.. Enumerable.Range(0, ComputedStyle.GroupCount).Select(_ => new HashSet<StyleGroup>())];

    /// <summary>Gives the one group that is equal to another.</summary>
    /// <param name="id">Which group it is.</param>
    /// <param name="group">The group.</param>
    /// <returns>The first such group there was.</returns>
    internal StyleGroup Intern(StyleGroupId id, StyleGroup group)
    {
        var groups = _groups[(int)id];

        if (groups.TryGetValue(group, out var same))
        {
            return same;
        }

        if (groups.Count == MostKept)
        {
            groups.Clear();
        }

        groups.Add(group);

        return group;
    }
}
