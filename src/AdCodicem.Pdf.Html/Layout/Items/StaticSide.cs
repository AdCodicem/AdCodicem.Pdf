namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Where something goes in the room there is for it, across or down.</summary>
internal enum StaticSide
{
    /// <summary>To the left, or the top.</summary>
    Before,

    /// <summary>To the middle.</summary>
    Middle,

    /// <summary>To the right, or the bottom.</summary>
    After,
}

/// <summary>Reads sides.</summary>
internal static class StaticSides
{
    /// <summary>Gives a side.</summary>
    /// <param name="isAfter">Whether it is the right, or the bottom.</param>
    /// <returns>The side.</returns>
    internal static StaticSide Of(bool isAfter) => isAfter ? StaticSide.After : StaticSide.Before;

    /// <summary>Gives how far from the left, or the top, what goes to a side is.</summary>
    /// <param name="side">The side.</param>
    /// <param name="free">The room it leaves; less than nothing where it goes out.</param>
    /// <returns>How far.</returns>
    internal static LayoutUnit Shift(StaticSide side, LayoutUnit free) => side switch
    {
        StaticSide.Middle => new LayoutUnit(free.Count / 2),
        StaticSide.After => free,
        _ => LayoutUnit.Zero,
    };
}
