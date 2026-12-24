namespace AdCodicem.Pdf.Documents;

/// <summary>How the file a link opens is compared with the names of a volume's parts (<see cref="PdfInternalPieceLinks.Matching"/>).</summary>
public enum PdfPieceLinkMatching
{
    /// <summary>By its name alone, whatever its folder and the case. The default: a link seldom tells where the volume's parts are now.</summary>
    FileName,

    /// <summary>
    /// By its whole path, whatever the case, once <c>.</c> and <c>..</c> are worked out: for a set whose folders hold files of one
    /// name. A relative path is followed from the folder of the part that holds the link, as its names give it.
    /// </summary>
    RelativePath,
}
