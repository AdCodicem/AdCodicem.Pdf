using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// Opens a file through the library's <see cref="IPdfReader"/>: under the default options for a verb that writes, under
/// options that open an encrypted document without decrypting it for one that only reads, each with the reader's guards
/// or, for a file the tool's user trusts, without them.
/// </summary>
internal sealed class DocumentOpener : IDocumentOpener
{
    private static readonly PdfReaderOptions Unbounded = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Unbounded };

    private readonly PdfReader _reader = new();
    private readonly PdfReader _encryptedReader = new(PdfReaderOptions.Default with { ThrowOnEncrypted = false });
    private readonly PdfReader _unboundedReader = new(Unbounded);
    private readonly PdfReader _unboundedEncryptedReader = new(Unbounded with { ThrowOnEncrypted = false });

    /// <summary>The options a part of a merge is opened under, with the reader's guards or without them.</summary>
    public static PdfReaderOptions ReaderOptions(bool unbounded) => unbounded ? Unbounded : PdfReaderOptions.Default;

    /// <summary>
    /// Settles the index of <paramref name="document"/>, as the library does before it changes a page or draws one: what a verb says of its pages, or
    /// finds in them by number, is said of those it still has then, which a rebuild may leave fewer, or none.
    /// </summary>
    public static void Settle(IPdfDocument document) => PdfDocument.Of(document).SettleIndex();

    /// <summary>
    /// Refuses <paramref name="document"/>, read from <paramref name="input"/>, where it has no page: a damaged file may have lost them all,
    /// and a run that said it changed them would leave an empty document in its place.
    /// </summary>
    /// <exception cref="ToolInputException">It has none.</exception>
    public static void RequirePages(IPdfDocument document, string input)
    {
        Settle(document);

        if (document.Pages.Count == 0)
        {
            throw new ToolInputException($"{input}: the document has no page{(document.Diagnostics.Count > 0 ? "; adpdf info says what is wrong with it" : string.Empty)}.");
        }
    }

    /// <inheritdoc/>
    public IPdfDocument Open(string path, bool allowEncrypted, bool unbounded)
    {
        var reader = (allowEncrypted, unbounded) switch
        {
            (false, false) => _reader,
            (true, false) => _encryptedReader,
            (false, true) => _unboundedReader,
            _ => _unboundedEncryptedReader,
        };

        try
        {
            return reader.Open(path);
        }
        catch (PdfEncryptedException exception)
        {
            throw new ToolInputException($"{path}: the document is encrypted, which this version cannot decrypt.", exception);
        }
        catch (PdfException exception)
        {
            throw new ToolInputException($"{path}: {ToolApplication.ForTheTool(exception)}", exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new ToolInputException($"{path}: {exception.WithoutParameter()}", exception);
        }
    }
}
