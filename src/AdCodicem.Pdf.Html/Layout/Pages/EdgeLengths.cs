namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A length on each side of a page or of a box of its margins, in CSS pixels: of its margins, its borders or its padding.</summary>
/// <param name="Top">Above.</param>
/// <param name="Right">On the right.</param>
/// <param name="Bottom">Below.</param>
/// <param name="Left">On the left.</param>
internal readonly record struct EdgeLengths(double Top, double Right, double Bottom, double Left)
{
    /// <summary>Gets what the left and the right take.</summary>
    internal double Across => Left + Right;

    /// <summary>Gets what the top and the bottom take.</summary>
    internal double Down => Top + Bottom;

    /// <summary>Adds what is around.</summary>
    public static EdgeLengths operator +(EdgeLengths one, EdgeLengths other) =>
        new(one.Top + other.Top, one.Right + other.Right, one.Bottom + other.Bottom, one.Left + other.Left);
}
