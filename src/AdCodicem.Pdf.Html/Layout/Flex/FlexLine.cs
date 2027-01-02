namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A line of the items of a flexible box.</summary>
/// <param name="First">Its first item, among those of the container.</param>
/// <param name="Count">How many it has.</param>
internal record struct FlexLine(int First, int Count)
{
    /// <summary>Gets or sets its cross size.</summary>
    internal LayoutUnit Cross { get; set; }

    /// <summary>Gets or sets where it starts, from where lines are put.</summary>
    internal LayoutUnit Start { get; set; }

    /// <summary>Gets or sets the least cross size it has, which is that of the line of items that are not there.</summary>
    internal LayoutUnit Strut { get; set; }

    /// <summary>Gets or sets what the items whose first lines stand together take.</summary>
    internal BaselineGroup FirstLines { get; set; }

    /// <summary>Gets or sets what those whose last lines do take.</summary>
    internal BaselineGroup LastLines { get; set; }
}

/// <summary>What items that stand on one baseline take across their line, with their margins.</summary>
/// <param name="Above">Above it.</param>
/// <param name="Below">Below it.</param>
internal readonly record struct BaselineGroup(LayoutUnit Above, LayoutUnit Below)
{
    /// <summary>One with no item.</summary>
    internal static readonly BaselineGroup None = new(LayoutUnit.Min, LayoutUnit.Min);

    /// <summary>Gets whether it has one.</summary>
    internal bool HasItems => Above > LayoutUnit.Min;

    /// <summary>Gets what they take in all.</summary>
    internal LayoutUnit Height => HasItems ? Above + Below : LayoutUnit.Zero;

    /// <summary>Gives it with one more.</summary>
    /// <param name="above">What the item has above its baseline.</param>
    /// <param name="below">What it has below.</param>
    /// <returns>The items.</returns>
    internal BaselineGroup With(LayoutUnit above, LayoutUnit below) => new(LayoutUnit.Longer(Above, above), LayoutUnit.Longer(Below, below));
}
