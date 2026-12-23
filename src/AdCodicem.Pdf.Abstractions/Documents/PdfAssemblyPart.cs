using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// One part of a document made of parts (<see cref="IPdfAssembler"/>): where its pages come from — a file, a stream a factory
/// gives, or a document the caller keeps open — and what is taken of it (<see cref="PdfAssemblyPartOptions"/>).
/// </summary>
/// <remarks>
/// Immutable. A file or a stream is opened when the assembler reads the part, under <see cref="PdfAssemblyOptions.ReaderOptions"/>,
/// and closed once the analysis, or the write, is done with it. A document the caller gives is read where it stands, and left
/// open; it is the caller's to keep unchanged between the analysis and the write.
/// </remarks>
public sealed class PdfAssemblyPart
{
    private PdfAssemblyPart(PdfAssemblyPartSource source, string? path, Func<Stream>? openStream, IPdfDocument? document, PdfAssemblyPartOptions? options)
    {
        Source = source;
        Path = path;
        OpenStream = openStream;
        Document = document;
        Options = options ?? PdfAssemblyPartOptions.Default;
    }

    /// <summary>Gets where the part's pages come from.</summary>
    public PdfAssemblyPartSource Source { get; }

    /// <summary>Gets the file the part reads, where <see cref="Source"/> is <see cref="PdfAssemblyPartSource.File"/>; otherwise null.</summary>
    public string? Path { get; }

    /// <summary>
    /// Gets the factory of the stream the part reads, where <see cref="Source"/> is <see cref="PdfAssemblyPartSource.Stream"/>;
    /// otherwise null. It is called each time the part is read — once by the analysis, once by the write —, and each stream
    /// it gives is disposed once read.
    /// </summary>
    public Func<Stream>? OpenStream { get; }

    /// <summary>
    /// Gets the document the part reads, where <see cref="Source"/> is <see cref="PdfAssemblyPartSource.Document"/>; otherwise
    /// null.
    /// </summary>
    public IPdfDocument? Document { get; }

    /// <summary>Gets what is taken of the part.</summary>
    public PdfAssemblyPartOptions Options { get; }

    /// <summary>Gives a part that reads the file at <paramref name="path"/>.</summary>
    /// <param name="path">The file.</param>
    /// <param name="options">What is taken of it; every page, in order, when null.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public static PdfAssemblyPart FromFile(string path, PdfAssemblyPartOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return new(PdfAssemblyPartSource.File, path, null, null, options);
    }

    /// <summary>
    /// Gives a part as <see cref="FromFile(string, PdfAssemblyPartOptions?)"/> does, its options built by <paramref name="configure"/>.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="configure">Sets what is taken of it, from <see cref="PdfAssemblyPartOptions.Default"/>.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public static PdfAssemblyPart FromFile(string path, Action<PdfAssemblyPartOptionsBuilder> configure) =>
        FromFile(path, PdfAssemblyPartOptionsBuilder.Apply(PdfAssemblyPartOptions.Default, configure));

    /// <summary>Gives a part that reads the streams <paramref name="openStream"/> gives.</summary>
    /// <remarks>
    /// A stream other than a <see cref="MemoryStream"/> that exposes its buffer is read into memory, as a document opened from a
    /// stream is, and held while the part is read: once for the analysis, then twice in a write — for its catalog, then its
    /// pages, and once more before them for a base other than the first part (<see cref="PdfAssemblyOptions.BasePart"/>) —,
    /// one such part at a time. Each read calls <paramref name="openStream"/> again. To keep a large part out of
    /// memory, give its file (<see cref="FromFile(string, PdfAssemblyPartOptions?)"/>).
    /// </remarks>
    /// <param name="openStream">Gives a readable, seekable stream of the part's file each time it is called.</param>
    /// <param name="options">What is taken of it; every page, in order, when null.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="openStream"/> is null.</exception>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public static PdfAssemblyPart FromStream(Func<Stream> openStream, PdfAssemblyPartOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(openStream);
        return new(PdfAssemblyPartSource.Stream, null, openStream, null, options);
    }

    /// <summary>
    /// Gives a part as <see cref="FromStream(Func{Stream}, PdfAssemblyPartOptions?)"/> does, its options built by <paramref name="configure"/>.
    /// </summary>
    /// <param name="openStream">Gives a readable, seekable stream of the part's file each time it is called.</param>
    /// <param name="configure">Sets what is taken of it, from <see cref="PdfAssemblyPartOptions.Default"/>.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="openStream"/> or <paramref name="configure"/> is null.</exception>
    public static PdfAssemblyPart FromStream(Func<Stream> openStream, Action<PdfAssemblyPartOptionsBuilder> configure) =>
        FromStream(openStream, PdfAssemblyPartOptionsBuilder.Apply(PdfAssemblyPartOptions.Default, configure));

    /// <summary>Gives a part that reads <paramref name="document"/>, which the caller keeps open.</summary>
    /// <param name="document">A document a reader of this library opened, with no edit pending.</param>
    /// <param name="options">What is taken of it; every page, in order, when null.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public static PdfAssemblyPart FromDocument(IPdfDocument document, PdfAssemblyPartOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new(PdfAssemblyPartSource.Document, null, null, document, options);
    }

    /// <summary>
    /// Gives a part as <see cref="FromDocument(IPdfDocument, PdfAssemblyPartOptions?)"/> does, its options built by <paramref name="configure"/>.
    /// </summary>
    /// <param name="document">A document a reader of this library opened, with no edit pending.</param>
    /// <param name="configure">Sets what is taken of it, from <see cref="PdfAssemblyPartOptions.Default"/>.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="configure"/> is null.</exception>
    public static PdfAssemblyPart FromDocument(IPdfDocument document, Action<PdfAssemblyPartOptionsBuilder> configure) =>
        FromDocument(document, PdfAssemblyPartOptionsBuilder.Apply(PdfAssemblyPartOptions.Default, configure));
}
