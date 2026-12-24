namespace AdCodicem.Pdf.Documents;

/// <summary>How a viewer first shows a portfolio's members (ISO 32000-1, 7.11.6, <c>/View</c>).</summary>
public enum PdfPortfolioView
{
    /// <summary>A table, a line for each member and a column for each field. The default.</summary>
    Details,

    /// <summary>A tile for each member.</summary>
    Tiles,

    /// <summary>Nothing: the members are hidden until the reader asks for them.</summary>
    Hidden,

    /// <summary>
    /// A navigator the portfolio embeds, a program for a Flash player, which PDF 2.0 deprecates. The library runs none.
    /// </summary>
    Navigator,
}
