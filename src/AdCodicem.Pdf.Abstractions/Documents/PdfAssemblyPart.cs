
namespace AdCodicem.Pdf.Documents;

/// <summary>
/// One part of a document made of parts (<see cref="IPdfAssembler"/>): where its pages come from — a file, a stream a factory
/// gives, a document the caller keeps open, or an image file — and what is taken of it (<see cref="PdfAssemblyPartOptions"/>).
/// </summary>
/// <remarks>
/// Immutable. A file, a stream or an image is opened when the assembler reads the part, under <see cref="PdfAssemblyOptions.ReaderOptions"/>,
/// and closed once the analysis, or the write, is done with it. A document the caller gives is read where it stands, and left
/// open; it is the caller's to keep unchanged between the analysis and the write.
/// </remarks>
public sealed class PdfAssemblyPart
{
    private PdfAssemblyPart(PdfAssemblyPartSource source, string? path, Func<Stream>? openStream, IPdfDocument? document, PdfAssemblyPartOptions? options, PdfImageSource? image = null, PdfImagePageOptions? imageOptions = null)
    {
        Source = source;
        Path = path;
        OpenStream = openStream;
        Document = document;
        Image = image;
        ImageOptions = imageOptions;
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

    /// <summary>Gets the image file the part reads, where <see cref="Source"/> is <see cref="PdfAssemblyPartSource.Image"/>; otherwise null.</summary>
    public PdfImageSource? Image { get; }

    /// <summary>
    /// Gets how the image becomes pages, where <see cref="Source"/> is <see cref="PdfAssemblyPartSource.Image"/>; otherwise null.
    /// </summary>
    public PdfImagePageOptions? ImageOptions { get; }

    /// <summary>Gets what is taken of the part.</summary>
    public PdfAssemblyPartOptions Options { get; }

    /// <summary>Gives a part that reads the file at <paramref name="path"/>.</summary>
    /// <param name="path">The file.</param>
    /// <param name="options">What is taken of it; every page, in order, when null.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public static PdfAssemblyPart FromFile(string path, PdfAssemblyPartOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return new(PdfAssemblyPartSource.File, path, null, null, options);
    }

    /// <summary>Gives a part that reads the streams <paramref name="openStream"/> gives.</summary>
    /// <remarks>
    /// A stream other than a <see cref="MemoryStream"/> that exposes its buffer is read into memory, as a document opened from a
    /// stream is, and held while the part is read: once for the analysis, then twice in a write — for its catalog, then its
    /// pages, and once more before them for a base other than the first part (<see cref="PdfAssemblyOptions.BasePart"/>) —,
    /// one such part at a time. Each read calls <paramref name="openStream"/> again. To keep a large part out of
    /// memory, give its file (<see cref="FromFile"/>).
    /// </remarks>
    /// <param name="openStream">Gives a readable, seekable stream of the part's file each time it is called.</param>
    /// <param name="options">What is taken of it; every page, in order, when null.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="openStream"/> is null.</exception>
    public static PdfAssemblyPart FromStream(Func<Stream> openStream, PdfAssemblyPartOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(openStream);
        return new(PdfAssemblyPartSource.Stream, null, openStream, null, options);
    }

    /// <summary>Gives a part that reads <paramref name="document"/>, which the caller keeps open.</summary>
    /// <param name="document">A document a reader of this library opened, with no edit pending.</param>
    /// <param name="options">What is taken of it; every page, in order, when null.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    public static PdfAssemblyPart FromDocument(IPdfDocument document, PdfAssemblyPartOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new(PdfAssemblyPartSource.Document, null, null, document, options);
    }

    /// <summary>
    /// Gives a part made of the image file at <paramref name="path"/>: a page for each of its frames, the image's data the
    /// file's own, never decoded.
    /// </summary>
    /// <remarks>
    /// A JPEG file (baseline or progressive) and a JPEG 2000 file (JP2, or a raw codestream) are taken. What the page could not
    /// take from the file, or took otherwise, is reported by the write under the <c>image.*</c> codes of
    /// <see cref="PdfOperationCode"/>. The file is read a piece at a time: memory follows its headers, not its pixels.
    /// </remarks>
    /// <param name="path">The image file.</param>
    /// <param name="imageOptions">How it becomes pages; <see cref="PdfImagePageOptions.Default"/> when null.</param>
    /// <param name="options">What is taken of it, its frames counted as pages; every frame, in order, when null.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public static PdfAssemblyPart FromImage(string path, PdfImagePageOptions? imageOptions = null, PdfAssemblyPartOptions? options = null) =>
        FromImage(PdfImageSource.FromFile(path), imageOptions, options);

    /// <summary>
    /// Gives a part made of the image file whose streams <paramref name="openStream"/> gives, as
    /// <see cref="FromImage(string, PdfImagePageOptions?, PdfAssemblyPartOptions?)"/> does of a file.
    /// </summary>
    /// <param name="openStream">
    /// Gives a readable, seekable stream of the image file each time it is called: once for the analysis, then twice in a
    /// write, once more for a base other than the first part. Each is read where it is, and disposed once read.
    /// </param>
    /// <param name="imageOptions">How it becomes pages; <see cref="PdfImagePageOptions.Default"/> when null.</param>
    /// <param name="options">What is taken of it, its frames counted as pages; every frame, in order, when null.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="openStream"/> is null.</exception>
    public static PdfAssemblyPart FromImage(Func<Stream> openStream, PdfImagePageOptions? imageOptions = null, PdfAssemblyPartOptions? options = null) =>
        FromImage(PdfImageSource.FromStream(openStream), imageOptions, options);

    private static PdfAssemblyPart FromImage(PdfImageSource image, PdfImagePageOptions? imageOptions, PdfAssemblyPartOptions? options) =>
        new(PdfAssemblyPartSource.Image, null, null, null, options, image, imageOptions ?? PdfImagePageOptions.Default);
}
