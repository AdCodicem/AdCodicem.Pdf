namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The output that writes the parts into a zip archive, a file (<see cref="PdfSplitOutput.ToZip(string, bool)"/>) or a stream
/// (<see cref="PdfSplitOutput.ToZip(System.IO.Stream)"/>).
/// </summary>
/// <remarks>
/// An archive that is a file is written under a temporary name beside its own, which it takes once whole: a write that fails,
/// or is canceled, leaves no archive. Into a stream, such a write leaves what was written before, without the directory that
/// ends an archive: no reader takes it for a whole one. The entries are dated 1980-01-01, so that the same split gives the
/// same bytes.
/// </remarks>
public sealed record PdfZipSplitOutput : PdfSplitOutput
{
    internal PdfZipSplitOutput(ZipPlace place) => Place = place;

    /// <summary>Gets where the archive goes.</summary>
    internal ZipPlace Place { get; }
}
