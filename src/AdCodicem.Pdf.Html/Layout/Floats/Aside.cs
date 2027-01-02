namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A box out of the flow, in the fragment it is painted with: a float in that of the block it is in, one that is positioned in that of the block that contains it.</summary>
/// <remarks>Where a float goes may be known after the block it is in has ended: one with nothing in the flow is where the margins of what comes next have it.</remarks>
/// <param name="line">How many lines of that block are above the one it is with; less than nothing where it is with none.</param>
/// <param name="isFloat">Whether it is a float.</param>
internal sealed class Aside(int line, bool isFloat)
{
    /// <summary>Gets how many lines are above the one it is with: where a page ends before that one, both go on the next. Less than nothing where it is with none.</summary>
    internal int Line { get; } = line;

    /// <summary>Gets whether it is a float.</summary>
    internal bool IsFloat { get; } = isFloat;

    /// <summary>Gets or sets the box, from the left and the top of the border of the fragment; null where this page shows nothing of it.</summary>
    internal PlacedFragment? Placed { get; set; }

    /// <summary>Gets what of it, where it is absolutely positioned, is under the end of the page; null where nothing is.</summary>
    internal AbsoluteRest? Rest { get; init; }

    /// <summary>Gives it from a top that is higher.</summary>
    /// <param name="down">How much higher.</param>
    /// <returns>The box.</returns>
    internal Aside Down(LayoutUnit down) => new(Line, IsFloat)
    {
        Placed = Placed is { } placed ? placed with { Top = placed.Top + down } : null,
        Rest = Rest is { } rest ? rest with { Top = rest.Top + down } : null,
    };
}
