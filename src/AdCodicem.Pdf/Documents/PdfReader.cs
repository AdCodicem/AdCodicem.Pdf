using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Opens documents under the options it was built with (ADR 64), reading their contents on demand: nothing is read past
/// what the cross-reference chain and the trailer need until the caller reads an object.
/// </summary>
/// <remarks>
/// A reader holds no state beyond its options, so one instance serves any number of threads and can be registered as a
/// singleton, as the <see cref="IPdfReader"/> its callers depend on. Each <see cref="PdfDocument"/> it opens, on the other
/// hand, belongs to one thread at a time, and is the caller's to dispose of.
/// </remarks>
public sealed class PdfReader : IPdfReader
{
    /// <summary>Initializes a reader.</summary>
    /// <param name="options">How to open a document; <see cref="PdfReaderOptions.Default"/> when null.</param>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public PdfReader(PdfReaderOptions? options = null) => Options = options ?? PdfReaderOptions.Default;

    /// <summary>Initializes a reader with the options <paramref name="configure"/> builds.</summary>
    /// <param name="configure">Sets how to open a document, from <see cref="PdfReaderOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfReader(Action<PdfReaderOptionsBuilder> configure)
        : this(PdfReaderOptionsBuilder.Apply(PdfReaderOptions.Default, configure))
    {
    }

    /// <inheritdoc/>
    public PdfReaderOptions Options { get; }

    /// <summary>Opens a document from a file, reading its contents on demand.</summary>
    /// <param name="path">
    /// The path of the file, which stays open until the document is disposed. A file another process cuts meanwhile is
    /// read as <see cref="PdfFileSource.FromFile"/> says.
    /// </param>
    /// <param name="progress">
    /// Where the opening reports how far it has gone (<see cref="PdfProgressStage.Indexing"/>, and
    /// <see cref="PdfProgressStage.Rebuilding"/> when it rebuilds the index), or null. It is called on the opening's thread,
    /// in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the opening, checked before each cross-reference section and each megabyte of a rebuild's scan.
    /// </param>
    /// <returns>The document, open.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is null or empty.</exception>
    /// <exception cref="PdfFormatException">The file is empty, or no object could be found in it.</exception>
    /// <exception cref="PdfEncryptedException">
    /// The document is encrypted, and <see cref="PdfReaderOptions.ThrowOnEncrypted"/> is set, as it is by default.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Opening reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> was canceled; the file the document opened is released.
    /// </exception>
    public PdfDocument Open(string path, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        cancellationToken.ThrowIfCancellationRequested();
        return Open(PdfFileSource.FromFile(path), ownsSource: true, progress, cancellationToken);
    }

    /// <summary>Opens a document from bytes already in memory.</summary>
    /// <param name="bytes">The bytes of the file, which the document reads where they are, not copied.</param>
    /// <param name="progress">
    /// Where the opening reports how far it has gone (<see cref="PdfProgressStage.Indexing"/>, and
    /// <see cref="PdfProgressStage.Rebuilding"/> when it rebuilds the index), or null. It is called on the opening's thread,
    /// in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the opening, checked before each cross-reference section and each megabyte of a rebuild's scan.
    /// </param>
    /// <returns>The document, open.</returns>
    /// <exception cref="PdfFormatException">The bytes are empty, or no object could be found in them.</exception>
    /// <exception cref="PdfEncryptedException">
    /// The document is encrypted, and <see cref="PdfReaderOptions.ThrowOnEncrypted"/> is set, as it is by default.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Opening reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public PdfDocument Open(ReadOnlyMemory<byte> bytes, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        Open(PdfFileSource.FromMemory(bytes), ownsSource: true, progress, cancellationToken);

    /// <summary>
    /// Opens a document from a stream: from its start when it can seek, whatever its position, and from where it stands
    /// when it cannot.
    /// </summary>
    /// <remarks>
    /// A <see cref="MemoryStream"/> itself that exposes its buffer — one written to after <c>new MemoryStream()</c> or
    /// <c>new MemoryStream(capacity)</c>, or built with <c>publiclyVisible: true</c> — is read in that buffer, without a
    /// copy. Any other stream, a seekable one or a type derived from <see cref="MemoryStream"/> included, is copied into
    /// memory as the document opens, into an array of its length when it can seek: to read a file without holding it,
    /// open it from its path.
    /// </remarks>
    /// <param name="stream">
    /// The stream that holds the file. It is the document's until the document is disposed: neither write to it, move
    /// it, nor dispose of it meanwhile. The document does not dispose of it, and leaves its position unspecified.
    /// </param>
    /// <param name="progress">
    /// Where the opening reports how far it has gone (<see cref="PdfProgressStage.Indexing"/>, and
    /// <see cref="PdfProgressStage.Rebuilding"/> when it rebuilds the index), or null. It is called on the opening's thread,
    /// in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the opening, checked before the stream is copied, and before each cross-reference section and each megabyte
    /// of a rebuild's scan.
    /// </param>
    /// <returns>The document, open.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="PdfFormatException">
    /// What was read from the stream is empty, or no object could be found in it.
    /// </exception>
    /// <exception cref="PdfEncryptedException">
    /// The document is encrypted, and <see cref="PdfReaderOptions.ThrowOnEncrypted"/> is set, as it is by default.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Opening reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public PdfDocument Open(Stream stream, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        cancellationToken.ThrowIfCancellationRequested();
        return Open(PdfFileSource.FromStream(stream), ownsSource: true, progress, cancellationToken);
    }

    /// <summary>
    /// Opens a document from a stream, reading the stream asynchronously: from its start when it can seek, whatever its
    /// position, and from where it stands when it cannot.
    /// </summary>
    /// <remarks>
    /// The stream is read as <see cref="Open(Stream, IProgress{PdfProgress}?, CancellationToken)"/> reads it — a
    /// <see cref="MemoryStream"/> that exposes its buffer read in that buffer, any other stream copied into memory —, but
    /// through <see cref="Stream.ReadAsync(Memory{byte}, CancellationToken)"/> alone, never
    /// <see cref="Stream.Read(byte[], int, int)"/>, which a stream such as an ASP.NET Core request body refuses by default.
    /// The document is then read from memory, synchronously. To read a file without holding it, open it from its path.
    /// </remarks>
    /// <param name="stream">
    /// The stream that holds the file. The document does not dispose of it, and leaves its position unspecified.
    /// </param>
    /// <param name="progress">
    /// Where the opening reports how far it has gone (<see cref="PdfProgressStage.Indexing"/>, and
    /// <see cref="PdfProgressStage.Rebuilding"/> when it rebuilds the index), or null. It is called on the opening's thread,
    /// in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the opening: the stream's reads, then the opening, checked before each cross-reference section and each
    /// megabyte of a rebuild's scan.
    /// </param>
    /// <returns>The document, open.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null, refused at the call.</exception>
    /// <exception cref="PdfFormatException">
    /// What was read from the stream is empty, or no object could be found in it.
    /// </exception>
    /// <exception cref="PdfEncryptedException">
    /// The document is encrypted, and <see cref="PdfReaderOptions.ThrowOnEncrypted"/> is set, as it is by default.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Opening reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public ValueTask<PdfDocument> OpenAsync(Stream stream, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        // Refused at the call, not when the task is awaited.
        ArgumentNullException.ThrowIfNull(stream);
        return OpenBufferedAsync(stream, progress, cancellationToken);
    }

    /// <summary>
    /// Opens a document from a source, which the document takes over or leaves to the caller as
    /// <paramref name="ownsSource"/> says.
    /// </summary>
    /// <param name="source">The bytes of the file.</param>
    /// <param name="ownsSource">
    /// Whether the document takes <paramref name="source"/> over: when true, disposing of the document disposes of the
    /// source, and so does an opening that fails, or is canceled; when false, the source stays the caller's to dispose of.
    /// </param>
    /// <param name="progress">
    /// Where the opening reports how far it has gone (<see cref="PdfProgressStage.Indexing"/>, and
    /// <see cref="PdfProgressStage.Rebuilding"/> when it rebuilds the index), or null. It is called on the opening's thread,
    /// in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the opening, checked before each cross-reference section and each megabyte of a rebuild's scan.
    /// </param>
    /// <returns>The document, open.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="PdfFormatException">The source is empty, or no object could be found in it.</exception>
    /// <exception cref="PdfEncryptedException">
    /// The document is encrypted, and <see cref="PdfReaderOptions.ThrowOnEncrypted"/> is set, as it is by default.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Opening reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A read of <paramref name="source"/> returned a count below 0 or above what it was asked for, which
    /// <see cref="PdfFileSource.Read"/> forbids.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> was canceled; a source the document owns is released.
    /// </exception>
    public PdfDocument Open(PdfFileSource source, bool ownsSource, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        PdfDocument.Open(source, Options, ownsSource, new OperationMonitor(progress, cancellationToken));

    IPdfDocument IPdfReader.Open(string path, IProgress<PdfProgress>? progress, CancellationToken cancellationToken) =>
        Open(path, progress, cancellationToken);

    IPdfDocument IPdfReader.Open(ReadOnlyMemory<byte> bytes, IProgress<PdfProgress>? progress, CancellationToken cancellationToken) =>
        Open(bytes, progress, cancellationToken);

    IPdfDocument IPdfReader.Open(Stream stream, IProgress<PdfProgress>? progress, CancellationToken cancellationToken) =>
        Open(stream, progress, cancellationToken);

    IPdfDocument IPdfReader.Open(PdfFileSource source, bool ownsSource, IProgress<PdfProgress>? progress, CancellationToken cancellationToken) =>
        Open(source, ownsSource, progress, cancellationToken);

    // OpenAsync refuses a null stream at the call; the interface's does too, the task wrapped only once it is made.
    ValueTask<IPdfDocument> IPdfReader.OpenAsync(Stream stream, IProgress<PdfProgress>? progress, CancellationToken cancellationToken) =>
        AsDocument(OpenAsync(stream, progress, cancellationToken));

    private static async ValueTask<IPdfDocument> AsDocument(ValueTask<PdfDocument> opening) => await opening.ConfigureAwait(false);

    private async ValueTask<PdfDocument> OpenBufferedAsync(Stream stream, IProgress<PdfProgress>? progress, CancellationToken cancellationToken)
    {
        var source = await PdfFileSource.FromStreamAsync(stream, cancellationToken).ConfigureAwait(false);
        return Open(source, ownsSource: true, progress, cancellationToken);
    }
}
