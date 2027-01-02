namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>A box that stays at one place of each page (<c>position: fixed</c>).</summary>
/// <param name="Box">The box.</param>
/// <param name="Level">
/// The <c>z-index</c> it is drawn at on a page: that of the outermost box around it that has the levels of what is in it to itself, or its own where there is none.
/// A page may have it and nothing of what it is in.
/// </param>
internal sealed record FixedBox(Box Box, double Level);
