namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where the bytes of an image file come from: a file (<see cref="PdfFilePath"/>), or the streams a factory gives
/// (<see cref="PdfStreamFactory"/>).
/// </summary>
/// <remarks>
/// The image is read where it lies, its headers alone held in memory: its data is copied from the file or the stream to the
/// document written, a piece at a time, and decoded only where it must be encoded
/// otherwise (<see cref="PdfImagePageOptions.AllowLosslessRewrites"/>). The default of the type names no file, and is refused wherever a
/// source is taken.
/// </remarks>
public union PdfImageSource(PdfFilePath, PdfStreamFactory)
{
    /// <summary>Gives a source that reads the file at <paramref name="path"/>.</summary>
    /// <param name="path">The image file.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public static PdfImageSource FromFile(string path) => new PdfFilePath(path);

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
        return new PdfStreamFactory(openStream);
    }
}
