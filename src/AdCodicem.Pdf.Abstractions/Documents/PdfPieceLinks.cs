namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a document made of parts does with their links to one another's files (<see cref="PdfAssemblyOptions.PieceLinks"/>):
/// make them internal (<see cref="PdfInternalPieceLinks"/>), or leave them as they are (<see cref="PdfUntouchedPieceLinks"/>).
/// Immutable.
/// </summary>
public closed record PdfPieceLinks
{
    /// <summary>Gets the choice that leaves every link to a file as its part has it.</summary>
    public static PdfUntouchedPieceLinks Untouched { get; } = new();

    /// <summary>Gives the choice that makes a link to a part's file lead into the document written.</summary>
    /// <param name="matching">How the file a link opens is compared with the parts' names: by its file name, by default.</param>
    /// <param name="unresolved">What becomes of a link to a PDF file that is none of the parts: kept, by default.</param>
    /// <returns>The choice.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A value is not one its type defines.</exception>
    public static PdfInternalPieceLinks Internal(
        PdfPieceLinkMatching matching = PdfPieceLinkMatching.FileName,
        PdfUnresolvedPieceLinks unresolved = PdfUnresolvedPieceLinks.Keep)
    {
        if (!Enum.IsDefined(matching))
        {
            throw new ArgumentOutOfRangeException(nameof(matching), matching, "The value is not a way to match a piece.");
        }

        if (!Enum.IsDefined(unresolved))
        {
            throw new ArgumentOutOfRangeException(nameof(unresolved), unresolved, "The value is not a policy for unresolved links.");
        }

        return new PdfInternalPieceLinks(matching, unresolved);
    }
}
