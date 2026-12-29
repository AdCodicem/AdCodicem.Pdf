namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What becomes of one box of a page (<see cref="PdfPageBoxChanges"/>): a <see cref="PdfKeptBox"/>, a <see cref="PdfRemovedBox"/> or a
/// <see cref="PdfGivenBox"/>, which the members below give.
/// </summary>
public closed record PdfBoxChange
{
    /// <summary>Gets the change that leaves the box as it is.</summary>
    public static PdfBoxChange Keep { get; } = new PdfKeptBox();

    /// <summary>Gets the change that takes the box away: the page then has the one readers assume in its place.</summary>
    public static PdfBoxChange Remove { get; } = new PdfRemovedBox();

    /// <summary>Gives the change that sets the box.</summary>
    /// <param name="box">The box, in the page's own units and coordinates.</param>
    /// <returns>The change.</returns>
    /// <exception cref="ArgumentException"><paramref name="box"/> covers no area.</exception>
    public static PdfBoxChange Set(PdfRectangle box) => new PdfGivenBox(box);
}
