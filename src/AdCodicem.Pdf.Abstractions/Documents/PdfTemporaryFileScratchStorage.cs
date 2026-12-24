namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A file in the system's temporary directory, made by <see cref="PdfScratchStorage.TemporaryFiles"/>: readable by its owner
/// alone, and with no name once made where the system allows it.
/// </summary>
public sealed record PdfTemporaryFileScratchStorage : PdfScratchStorage
{
    internal PdfTemporaryFileScratchStorage()
    {
    }
}
