namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A length of the layout: a count of 64ths of a CSS pixel in 32 bits, as browsers have it. What goes past either end stays there.</summary>
/// <remarks>Sums of them are exact, so that boxes side by side take what they take in all, in whatever order they are added.</remarks>
/// <param name="Count">How many 64ths.</param>
internal readonly record struct LayoutUnit(int Count) : IComparable<LayoutUnit>
{
    private const double PerPixel = 64;

    /// <summary>The longest length.</summary>
    internal static readonly LayoutUnit Max = new(int.MaxValue);

    /// <summary>The length furthest under nothing.</summary>
    internal static readonly LayoutUnit Min = new(int.MinValue);

    /// <summary>One CSS pixel.</summary>
    internal static readonly LayoutUnit Pixel = new((int)PerPixel);

    /// <summary>Gets no length.</summary>
    internal static LayoutUnit Zero => default;

    /// <summary>Gets the length in CSS pixels.</summary>
    internal double Pixels => Count / PerPixel;

    /// <summary>What a product of whole lengths may miss a whole count by, as <c>1in / 3 * 3</c> does.</summary>
    private const double Slack = 1e-6;

    /// <summary>Gives a length cut to a count of 64ths: the thirds of a width do not come to more than the width.</summary>
    /// <param name="pixels">The length in CSS pixels; what is no number is none.</param>
    /// <returns>The length.</returns>
    internal static LayoutUnit Of(double pixels) => new(int.CreateSaturating(Math.Truncate((pixels * PerPixel) + Math.CopySign(Slack, pixels))));

    /// <summary>Gives the longer of two lengths.</summary>
    internal static LayoutUnit Longer(LayoutUnit one, LayoutUnit other) => one.Count >= other.Count ? one : other;

    /// <summary>Gives the shorter of two lengths.</summary>
    internal static LayoutUnit Shorter(LayoutUnit one, LayoutUnit other) => one.Count <= other.Count ? one : other;

    /// <inheritdoc/>
    public int CompareTo(LayoutUnit other) => Count.CompareTo(other.Count);

    /// <summary>Adds two lengths.</summary>
    public static LayoutUnit operator +(LayoutUnit one, LayoutUnit other) => new(int.CreateSaturating((long)one.Count + other.Count));

    /// <summary>Takes a length from another.</summary>
    public static LayoutUnit operator -(LayoutUnit one, LayoutUnit other) => new(int.CreateSaturating((long)one.Count - other.Count));

    /// <summary>Gives whether a length is shorter.</summary>
    public static bool operator <(LayoutUnit one, LayoutUnit other) => one.Count < other.Count;

    /// <summary>Gives whether a length is longer.</summary>
    public static bool operator >(LayoutUnit one, LayoutUnit other) => one.Count > other.Count;

    /// <summary>Gives whether a length is shorter, or the same.</summary>
    public static bool operator <=(LayoutUnit one, LayoutUnit other) => one.Count <= other.Count;

    /// <summary>Gives whether a length is longer, or the same.</summary>
    public static bool operator >=(LayoutUnit one, LayoutUnit other) => one.Count >= other.Count;
}
