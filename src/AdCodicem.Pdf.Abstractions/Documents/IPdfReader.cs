using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Opens documents under the options it was built with, reading their contents on demand: the one way a caller opens a
/// file it holds as a path, bytes, a stream or a source.
/// </summary>
/// <remarks>
/// <see cref="IPdfReader"/> implements it; a caller depends on the interface, which a test substitutes, and registers the
/// implementation as a singleton.
/// </remarks>
public interface IPdfReader
{
    /// <summary>Gets how this reader opens a document.</summary>
    PdfReaderOptions Options { get; }

    /// <summary>Opens a document from a file, reading its contents on demand.</summary>
    /// <param name="path">The path of the file, which stays open until the document is disposed.</param>
    /// <param name="progress">Where the opening reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the opening.</param>
    /// <returns>The document, open.</returns>
    IPdfDocument Open(string path, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Opens a document from bytes already in memory.</summary>
    /// <param name="bytes">The bytes of the file, which the document reads where they are, not copied.</param>
    /// <param name="progress">Where the opening reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the opening.</param>
    /// <returns>The document, open.</returns>
    IPdfDocument Open(ReadOnlyMemory<byte> bytes, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Opens a document from a stream.</summary>
    /// <param name="stream">The stream that holds the file, the document's until it is disposed, and left open.</param>
    /// <param name="progress">Where the opening reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the opening.</param>
    /// <returns>The document, open.</returns>
    IPdfDocument Open(Stream stream, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Opens a document from a stream, reading the stream asynchronously.</summary>
    /// <param name="stream">The stream that holds the file, left open.</param>
    /// <param name="progress">Where the opening reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the opening.</param>
    /// <returns>The document, open.</returns>
    ValueTask<IPdfDocument> OpenAsync(Stream stream, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a document from a source, which the document takes over or leaves to the caller as
    /// <paramref name="ownsSource"/> says.
    /// </summary>
    /// <param name="source">The bytes of the file.</param>
    /// <param name="ownsSource">Whether disposing of the document disposes of <paramref name="source"/>.</param>
    /// <param name="progress">Where the opening reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the opening.</param>
    /// <returns>The document, open.</returns>
    IPdfDocument Open(PdfFileSource source, bool ownsSource, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);
}
