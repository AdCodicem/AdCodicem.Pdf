namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A rectangle of a page, in CSS pixels from its top left, before the page is turned.</summary>
/// <param name="Left">Its left edge.</param>
/// <param name="Top">Its top edge.</param>
/// <param name="Width">Its width.</param>
/// <param name="Height">Its height.</param>
internal readonly record struct PageArea(double Left, double Top, double Width, double Height)
{
    /// <summary>Takes what is around from the rectangle.</summary>
    /// <param name="edges">What is on each side; less than nothing where the rectangle grows.</param>
    /// <returns>What is left.</returns>
    internal PageArea Within(EdgeLengths edges) => new(Left + edges.Left, Top + edges.Top, Width - edges.Across, Height - edges.Down);
}
