namespace AdCodicem.Pdf.Documents;

/// <summary>Where the bytes of an image file come from: a file, or the streams a factory gives.</summary>
/// <remarks>
/// Immutable. The image is read where it lies, its headers alone held in memory: its data is copied from the file or the
/// stream to the document written, a piece at a time, and never decoded.
/// </remarks>
public sealed class PdfImageSource
{
    private PdfImageSource(string? path, Func<Stream>? openStream)
    {
        Path = path;
        OpenStream = openStream;
    }

    /// <summary>Gets the image file, or null for a source that reads streams.</summary>
    public string? Path { get; }

    /// <summary>
    /// Gets the factory of the streams the image is read from, or null for a source that reads a file. Each stream it gives is
    /// disposed once read; the one <see cref="IPdfPageCollection.InsertImage"/> takes, when the document is.
    /// </summary>
    public Func<Stream>? OpenStream { get; }

    /// <summary>Gives a source that reads the file at <paramref name="path"/>.</summary>
    /// <param name="path">The image file.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public static PdfImageSource FromFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return new(path, null);
    }

    /// <summary>Gives a source that reads the streams <paramref name="openStream"/> gives.</summary>
    /// <remarks>
    /// A stream is read from its start, whatever its position, and where it is: it is not copied into memory, which is why one
    /// that cannot seek is refused when it is opened. It must give the same bytes each time.
    /// </remarks>
    /// <param name="openStream">Gives a readable, seekable stream of the image file each time it is called.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="openStream"/> is null.</exception>
    public static PdfImageSource FromStream(Func<Stream> openStream)
    {
        ArgumentNullException.ThrowIfNull(openStream);
        return new(null, openStream);
    }
}
