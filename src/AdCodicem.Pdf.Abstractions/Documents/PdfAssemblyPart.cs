using System.Runtime.CompilerServices;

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
    private PdfAssemblyPart(PdfAssemblyPartSource source, PdfAssemblyPartOptions? options = null)
    {
        Source = source;
        Options = options ?? PdfAssemblyPartOptions.Default;
    }

    /// <summary>Gets where the part's pages come from.</summary>
    public PdfAssemblyPartSource Source { get; }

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
    public static PdfAssemblyPart FromFile(string path, PdfAssemblyPartOptions? options = null) => new(new PdfFilePath(path), options);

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
        return new(new PdfStreamFactory(openStream), options);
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
        return new(new PdfAssemblyPartSource(document), options);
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

    /// <summary>Gives a part that reads the file <paramref name="file"/> gives, whose source, where it has one, is read in place.</summary>
    internal static PdfAssemblyPart FromFactory(PdfStreamFactory file, PdfAssemblyPartOptions options) => new(file, options);

    /// <summary>
    /// Gives a part made of the image file at <paramref name="path"/>: a page for each of its frames, the image's data the
    /// file's own wherever PDF can hold it (<see cref="PdfImagePageOptions.AllowLosslessRewrites"/>).
    /// </summary>
    /// <remarks>
    /// A JPEG file (baseline or progressive), a JPEG 2000 file (JP2, or a raw codestream), a TIFF file and a PNG file are taken. A
    /// frame a TIFF file cuts into strips or tiles is as many images on its page. What the page could not take from the file, or
    /// took otherwise, is reported by the write under the <c>image.*</c> codes of <see cref="PdfOperationCode"/>. The file is read
    /// a piece at a time: memory follows its headers, or a few of its rows, not its size.
    /// </remarks>
    /// <param name="path">The image file.</param>
    /// <param name="imageOptions">How it becomes pages; <see cref="PdfImagePageOptions.Default"/> when null.</param>
    /// <param name="options">What is taken of it, its frames counted as pages; every frame, in order, when null.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public static PdfAssemblyPart FromImage(string path, PdfImagePageOptions? imageOptions = null, PdfAssemblyPartOptions? options = null) =>
        new(new PdfImagePart(PdfImageSource.FromFile(path), imageOptions), options);

    /// <summary>
    /// Gives a part as <see cref="FromImage(string, PdfImagePageOptions?, PdfAssemblyPartOptions?)"/> does, how it becomes pages built in place.
    /// </summary>
    /// <param name="path">The image file.</param>
    /// <param name="imageOptions">Sets how it becomes pages, from <see cref="PdfImagePageOptions.Default"/>.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="imageOptions"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public static PdfAssemblyPart FromImage(string path, Action<PdfImagePageOptionsBuilder> imageOptions) =>
        FromImage(path, PdfImagePageOptionsBuilder.Apply(PdfImagePageOptions.Default, imageOptions));

    /// <summary>
    /// Gives a part as <see cref="FromImage(string, PdfImagePageOptions?, PdfAssemblyPartOptions?)"/> does, what is taken of it built in place.
    /// </summary>
    /// <remarks>
    /// Name the argument: <c>PdfAssemblyPart.FromImage(image, options: part => Annex(part))</c>. Without its name, a lambda whose
    /// parameter has no type is ambiguous with the one that sets how the image becomes pages, unless it calls a verb that only
    /// one of the two builders has.
    /// </remarks>
    /// <param name="path">The image file.</param>
    /// <param name="options">Sets what is taken of it, from <see cref="PdfAssemblyPartOptions.Default"/>.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public static PdfAssemblyPart FromImage(string path, Action<PdfAssemblyPartOptionsBuilder> options) =>
        FromImage(path, options: PdfAssemblyPartOptionsBuilder.Apply(PdfAssemblyPartOptions.Default, options));

    /// <summary>
    /// Gives a part as <see cref="FromImage(string, PdfImagePageOptions?, PdfAssemblyPartOptions?)"/> does, both options built in place.
    /// </summary>
    /// <remarks>Neither may be null: to set one alone, call the overload that takes it, or give both as options.</remarks>
    /// <param name="path">The image file.</param>
    /// <param name="imageOptions">Sets how it becomes pages, from <see cref="PdfImagePageOptions.Default"/>.</param>
    /// <param name="options">Sets what is taken of it, from <see cref="PdfAssemblyPartOptions.Default"/>.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/>, <paramref name="imageOptions"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public static PdfAssemblyPart FromImage(string path, Action<PdfImagePageOptionsBuilder> imageOptions, Action<PdfAssemblyPartOptionsBuilder> options) =>
        FromImage(path, PdfImagePageOptionsBuilder.Apply(PdfImagePageOptions.Default, imageOptions), PdfAssemblyPartOptionsBuilder.Apply(PdfAssemblyPartOptions.Default, options));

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
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public static PdfAssemblyPart FromImage(Func<Stream> openStream, PdfImagePageOptions? imageOptions = null, PdfAssemblyPartOptions? options = null) =>
        new(new PdfImagePart(PdfImageSource.FromStream(openStream), imageOptions), options);

    /// <summary>
    /// Gives a part as <see cref="FromImage(Func{Stream}, PdfImagePageOptions?, PdfAssemblyPartOptions?)"/> does, how it becomes pages built in place.
    /// </summary>
    /// <param name="openStream">Gives a readable, seekable stream of the image file each time it is called.</param>
    /// <param name="imageOptions">Sets how it becomes pages, from <see cref="PdfImagePageOptions.Default"/>.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="openStream"/> or <paramref name="imageOptions"/> is null.</exception>
    public static PdfAssemblyPart FromImage(Func<Stream> openStream, Action<PdfImagePageOptionsBuilder> imageOptions) =>
        FromImage(openStream, PdfImagePageOptionsBuilder.Apply(PdfImagePageOptions.Default, imageOptions));

    /// <summary>
    /// Gives a part as <see cref="FromImage(Func{Stream}, PdfImagePageOptions?, PdfAssemblyPartOptions?)"/> does, what is taken of it built in place.
    /// </summary>
    /// <remarks>
    /// Name the argument: <c>PdfAssemblyPart.FromImage(image, options: part => Annex(part))</c>. Without its name, a lambda whose
    /// parameter has no type is ambiguous with the one that sets how the image becomes pages, unless it calls a verb that only
    /// one of the two builders has.
    /// </remarks>
    /// <param name="openStream">Gives a readable, seekable stream of the image file each time it is called.</param>
    /// <param name="options">Sets what is taken of it, from <see cref="PdfAssemblyPartOptions.Default"/>.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="openStream"/> or <paramref name="options"/> is null.</exception>
    public static PdfAssemblyPart FromImage(Func<Stream> openStream, Action<PdfAssemblyPartOptionsBuilder> options) =>
        FromImage(openStream, options: PdfAssemblyPartOptionsBuilder.Apply(PdfAssemblyPartOptions.Default, options));

    /// <summary>
    /// Gives a part as <see cref="FromImage(Func{Stream}, PdfImagePageOptions?, PdfAssemblyPartOptions?)"/> does, both options built in place.
    /// </summary>
    /// <remarks>Neither may be null: to set one alone, call the overload that takes it, or give both as options.</remarks>
    /// <param name="openStream">Gives a readable, seekable stream of the image file each time it is called.</param>
    /// <param name="imageOptions">Sets how it becomes pages, from <see cref="PdfImagePageOptions.Default"/>.</param>
    /// <param name="options">Sets what is taken of it, from <see cref="PdfAssemblyPartOptions.Default"/>.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="openStream"/>, <paramref name="imageOptions"/> or <paramref name="options"/> is null.</exception>
    public static PdfAssemblyPart FromImage(Func<Stream> openStream, Action<PdfImagePageOptionsBuilder> imageOptions, Action<PdfAssemblyPartOptionsBuilder> options) =>
        FromImage(openStream, PdfImagePageOptionsBuilder.Apply(PdfImagePageOptions.Default, imageOptions), PdfAssemblyPartOptionsBuilder.Apply(PdfAssemblyPartOptions.Default, options));
}
