namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The choice that makes a link to a part's file lead into the document written (<see cref="PdfPieceLinks.Internal"/>): to the
/// page or the named destination the link gives, or to the part's first page where it gives none.
/// </summary>
/// <remarks>
/// A part answers to its own file name and to its <see cref="PdfAssemblyPartOptions.Names"/>. A name two parts answer to is
/// nobody's: a link that gives it is kept as it is, and reported.
/// </remarks>
public sealed record PdfInternalPieceLinks : PdfPieceLinks
{
    internal PdfInternalPieceLinks(PdfPieceLinkMatching matching, PdfUnresolvedPieceLinks unresolved) =>
        (Matching, Unresolved) = (matching, unresolved);

    /// <summary>Gets how the file a link opens is compared with the parts' names.</summary>
    public PdfPieceLinkMatching Matching { get; }

    /// <summary>Gets what becomes of a link to a PDF file that is none of the parts.</summary>
    public PdfUnresolvedPieceLinks Unresolved { get; }
}
