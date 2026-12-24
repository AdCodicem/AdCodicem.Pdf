namespace AdCodicem.Pdf.Documents;

/// <summary>What a volume does with a link to a PDF file that is none of its parts (<see cref="PdfInternalPieceLinks.Unresolved"/>).</summary>
public enum PdfUnresolvedPieceLinks
{
    /// <summary>The link is kept as it is, and reported: the file may travel beside the volume. The default.</summary>
    Keep,

    /// <summary>The link is removed, and reported.</summary>
    Remove,
}
