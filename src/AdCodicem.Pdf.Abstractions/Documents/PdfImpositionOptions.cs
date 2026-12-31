namespace AdCodicem.Pdf.Documents;

/// <summary>How <see cref="IPdfImposer"/> lays the pages of a document on sheets: immutable, and safe to share.</summary>
public sealed record PdfImpositionOptions
{
    /// <summary>Gets the options an imposer takes when none are given: two pages side by side, at their own size.</summary>
    public static PdfImpositionOptions Default { get; } = new();

    /// <summary>Gets how the pages are laid; a grid of two columns and one row by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfImpositionLayout Layout
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Layout));
            field = value;
        }
    } = PdfImpositionLayout.Grid(2, 1);

    /// <summary>Gets what size the sheets have; <see cref="PdfImpositionSheet.FromPages"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfImpositionSheet Sheet
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Sheet));
            field = value;
        }
    } = PdfImpositionSheet.FromPages;

    /// <summary>Gets the margin kept on each side of a sheet, in points; 0 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 0 to 14,400.</exception>
    public double Margin
    {
        get;
        init => field = Distance(value, nameof(Margin));
    }

    /// <summary>Gets the space between two cells side by side, or one above the other, in points; 0 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 0 to 14,400.</exception>
    public double CellSpacing
    {
        get;
        init => field = Distance(value, nameof(CellSpacing));
    }

    /// <summary>Gets a value indicating whether a thin line is drawn around each page; false by default.</summary>
    public bool Borders { get; init; }

    /// <summary>
    /// Gets a value indicating whether a page that fills its cell better turned is turned a quarter counterclockwise, as a landscape page in an upright
    /// cell; true by default. When false, every page stays upright.
    /// </summary>
    public bool TurnPages { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the annotations of the pages are drawn on the sheets, those a printer shows
    /// (<see cref="Annotations.PdfFlattenMode.AsPrinted"/>), as <see cref="Annotations.IPdfAnnotator.Flatten"/> draws them; false by default, which leaves them out.
    /// </summary>
    /// <remarks>
    /// Links are carried either way, and form fields left out. One without an appearance is left out too: <see cref="Annotations.IPdfAnnotator.DrawMissingAppearances"/>
    /// draws them in the document, which is then saved and laid.
    /// </remarks>
    public bool FlattenAnnotations { get; init; }

    /// <summary>
    /// Gets the options the sheets are written under — their version, their cross-reference format, their object streams —;
    /// <see cref="PdfSaveOptions.Default"/> by default. The sheets are a new document: their <see cref="PdfSaveOptions.Mode"/> is
    /// <see cref="PdfSaveMode.FullRewrite"/>. A certified document is refused unless
    /// their <see cref="PdfSaveOptions.Signatures"/> is <see cref="PdfSignaturePolicy.AllowInvalidatingSignatures"/>, and one whose fields are signed under
    /// <see cref="PdfSignaturePolicy.RefuseSignedDocuments"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">
    /// The value asks for <see cref="PdfSaveMode.Incremental"/>, or for object streams with a classic table, which cannot locate
    /// them.
    /// </exception>
    public PdfSaveOptions SaveOptions
    {
        get;
        init => field = NewDocumentSave.Checked(value, nameof(SaveOptions));
    } = PdfSaveOptions.Default;

    /// <summary>Gives a builder that starts from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfImpositionOptionsBuilder CreateBuilder() => new(new PdfImpositionOptions());

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfImpositionOptionsBuilder ToBuilder() => new(this);

    private static double Distance(double value, string name) =>
        value is >= 0 and <= 14_400 ? value : throw new ArgumentOutOfRangeException(name, value, "A margin, or the space between cells, is from 0 to 14,400 points.");
}
