using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// Opens a file through the library's <see cref="IPdfReader"/>: <paramref name="reader"/> for a verb that writes,
/// <paramref name="encryptedReader"/>, which opens an encrypted document without decrypting it, for one that only reads.
/// </summary>
internal sealed class DocumentOpener(IPdfReader reader, IPdfReader encryptedReader) : IDocumentOpener
{
    /// <summary>Builds the opener over the library's readers: the default options, and those that open an encrypted file.</summary>
    public DocumentOpener()
        : this(new PdfReader(), new PdfReader(PdfReaderOptions.Default with { ThrowOnEncrypted = false }))
    {
    }

    /// <inheritdoc/>
    public IPdfDocument Open(string path, bool allowEncrypted)
    {
        try
        {
            return (allowEncrypted ? encryptedReader : reader).Open(path);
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
