using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>Opens a file with <see cref="PdfDocument.Open(string, PdfReaderOptions?, IProgress{PdfProgress}?, CancellationToken)"/>.</summary>
internal sealed class DocumentOpener : IDocumentOpener
{
    private static readonly PdfReaderOptions Encrypted = PdfReaderOptions.Default with { ThrowOnEncrypted = false };

    /// <inheritdoc/>
    public PdfDocument Open(string path, bool allowEncrypted)
    {
        try
        {
            return PdfDocument.Open(path, allowEncrypted ? Encrypted : PdfReaderOptions.Default);
        }
        catch (PdfEncryptedException exception)
        {
            throw new ToolInputException($"{path}: the document is encrypted, which this version cannot decrypt.", exception);
        }
        catch (PdfException exception)
        {
            throw new ToolInputException($"{path}: {exception.Message}", exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new ToolInputException($"{path}: {exception.Message}", exception);
        }
    }
}
