using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>The sheet of a page and what is around its content (CSS Paged Media 3, section 3), in CSS pixels, before it is turned.</summary>
/// <param name="Width">The width of the sheet.</param>
/// <param name="Height">Its height.</param>
/// <param name="Margins">Its margins, where the boxes of the margins are; less than nothing where the content goes past the sheet.</param>
/// <param name="Border">Its border.</param>
/// <param name="Padding">Its padding.</param>
/// <param name="Rotation">How the page is turned once it is laid out.</param>
internal sealed record PageSheet(double Width, double Height, EdgeLengths Margins, EdgeLengths Border, EdgeLengths Padding, PdfPageRotation Rotation)
{
    /// <summary>Gets what the border of the page is around, and the border: what the boxes of the margins share the sides of.</summary>
    internal PageArea BorderBox => new PageArea(0, 0, Width, Height).Within(Margins);

    /// <summary>Gets where the content of the document goes. That of the first page is what <c>vw</c> and <c>vh</c> are shares of.</summary>
    internal PageArea Content => BorderBox.Within(Border + Padding);
}
