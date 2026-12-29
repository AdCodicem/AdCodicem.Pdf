namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A piece of a case file, in a document: its number, its title where it has one, and its pages, the whole document by default
/// (<see cref="IPdfStamper.Stamp(IPdfDocument, PdfExhibitStamp, IReadOnlyList{PdfPiece})"/>). Immutable, and compared by what it holds.
/// </summary>
/// <example>
/// <code>
/// var contract = new PdfPiece(PdfExhibitNumber.Create("1"), [0..14]) { Title = "Contrat du 3 mars 2026" };
/// </code>
/// </example>
public sealed record PdfPiece
{
    /// <summary>Initializes a piece that is a whole document.</summary>
    /// <param name="number">Its number.</param>
    /// <exception cref="ArgumentException"><paramref name="number"/> is its type's default, which is no number.</exception>
    public PdfPiece(PdfExhibitNumber number)
        : this(number, PdfPageSelection.EveryPage)
    {
    }

    /// <summary>Initializes a piece that is some pages of a document, a volume most often.</summary>
    /// <param name="number">Its number.</param>
    /// <param name="pages">Its pages.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="number"/> is its type's default, which is no number; or <paramref name="pages"/> holds no item.</exception>
    public PdfPiece(PdfExhibitNumber number, PdfPageSelection pages) => (Number, Pages) = (number, pages);

    /// <summary>Gets the piece's number. The caller gives it: the library numbers no piece itself.</summary>
    /// <exception cref="ArgumentException">The value is its type's default, which is no number.</exception>
    public PdfExhibitNumber Number
    {
        get;
        init => field = value.IsEmpty ? throw new ArgumentException("A piece has a number.", nameof(Number)) : value;
    }

    /// <summary>Gets the piece's pages, in the document's order whatever the order they are named in.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value holds no item.</exception>
    public PdfPageSelection Pages
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Pages));
            field = value.Items.Count > 0 ? value : throw new ArgumentException("No page is named: a piece has one page at least.", nameof(Pages));
        }
    }

    /// <summary>Gets the piece's title, written on its separator page as it is, braces included; null for a piece that has none.</summary>
    /// <exception cref="ArgumentException">The value is blank, or holds a control character or a lone surrogate.</exception>
    public string? Title
    {
        get;
        init => field = value is null ? null
            : string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("A title says something, or is null.", nameof(Title))
            : BatesText.CheckedAffix(value, nameof(Title));
    }
}
