namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What a box has on each of its sides: its border, its padding or its margins.</summary>
/// <param name="Top">Above.</param>
/// <param name="Right">On the right.</param>
/// <param name="Bottom">Below.</param>
/// <param name="Left">On the left.</param>
internal readonly record struct BoxEdges(LayoutUnit Top, LayoutUnit Right, LayoutUnit Bottom, LayoutUnit Left)
{
    /// <summary>Gets what the left and the right take.</summary>
    internal LayoutUnit Across => Left + Right;

    /// <summary>Gets what the top and the bottom take.</summary>
    internal LayoutUnit Down => Top + Bottom;

    /// <summary>Adds what is around.</summary>
    public static BoxEdges operator +(BoxEdges one, BoxEdges other) => new(one.Top + other.Top, one.Right + other.Right, one.Bottom + other.Bottom, one.Left + other.Left);
}
