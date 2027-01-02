namespace AdCodicem.Pdf.Html.Layout;

/// <summary>The room the floats leave at a place.</summary>
/// <param name="Left">Where it starts.</param>
/// <param name="Width">How wide it is: less than nothing where floats of the two sides are over one another.</param>
/// <param name="Until">The next place where it may be another; null where no float is there nor under it.</param>
/// <param name="IsNarrowed">Whether a float takes some of it.</param>
internal readonly record struct FloatRoom(LayoutUnit Left, LayoutUnit Width, LayoutUnit? Until, bool IsNarrowed)
{
    /// <summary>Gives whether something has room there. Where no float is in its way it has, however wide: it goes out.</summary>
    /// <param name="width">How wide it is.</param>
    /// <returns>Whether it does.</returns>
    internal bool Has(LayoutUnit width) => !IsNarrowed || width <= Width;
}
