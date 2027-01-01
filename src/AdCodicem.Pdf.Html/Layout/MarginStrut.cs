namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Margins that touch, which come to one (CSS 2.2, section 8.3.1): the longest of those that push, less the longest of those that pull.</summary>
/// <param name="Push">The longest that is positive.</param>
/// <param name="Pull">The farthest that is negative.</param>
internal readonly record struct MarginStrut(LayoutUnit Push, LayoutUnit Pull)
{
    /// <summary>Gets what they come to.</summary>
    internal LayoutUnit Sum => Push + Pull;

    /// <summary>Gives one margin.</summary>
    /// <param name="margin">The margin.</param>
    /// <returns>The strut.</returns>
    internal static MarginStrut Of(LayoutUnit margin) => new(LayoutUnit.Longer(margin, LayoutUnit.Zero), LayoutUnit.Shorter(margin, LayoutUnit.Zero));

    /// <summary>Adds the margins that touch these.</summary>
    /// <param name="other">Those.</param>
    /// <returns>All of them.</returns>
    internal MarginStrut With(MarginStrut other) => new(LayoutUnit.Longer(Push, other.Push), LayoutUnit.Shorter(Pull, other.Pull));
}
