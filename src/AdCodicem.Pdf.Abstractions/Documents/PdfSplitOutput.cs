namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where a split writes its parts: files of a folder (<see cref="PdfFolderSplitOutput"/>), entries of a zip archive
/// (<see cref="PdfZipSplitOutput"/>), or streams the caller opens (<see cref="PdfStreamSplitOutput"/>). Immutable.
/// </summary>
public closed record PdfSplitOutput
{
    /// <summary>Gives the output that writes each part as a file of the folder <paramref name="path"/>, under the plan's name.</summary>
    /// <param name="path">The folder, made where it does not exist.</param>
    /// <param name="overwrite">
    /// Whether a file already there under a part's name is replaced; false by default: the write refuses it before it writes
    /// anything.
    /// </param>
    /// <returns>The output.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public static PdfFolderSplitOutput ToFolder(string path, bool overwrite = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return new PdfFolderSplitOutput(path, overwrite);
    }

    /// <summary>Gives the output that writes the parts into a zip archive, the file <paramref name="path"/>.</summary>
    /// <param name="path">The archive's path.</param>
    /// <param name="overwrite">
    /// Whether a file already there is replaced; false by default: the write refuses it before it writes anything. It refuses a
    /// pipe or a device either way, with an <see cref="ArgumentException"/>: give <see cref="ToZip(Stream)"/> its stream.
    /// </param>
    /// <returns>The output.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public static PdfZipSplitOutput ToZip(string path, bool overwrite = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return new PdfZipSplitOutput(new ZipFilePlace(path, overwrite));
    }

    /// <summary>Gives the output that writes the parts into a zip archive, into <paramref name="stream"/>.</summary>
    /// <param name="stream">
    /// The stream, written from where it stands and left open. Where it does not seek, as a response's body, the parts are deflated, which
    /// lets a reader take the archive as it comes; where it does, they are stored as they are.
    /// </param>
    /// <returns>The output, for one write.</returns>
    /// <exception cref="ArgumentException"><paramref name="stream"/> does not write.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    public static PdfZipSplitOutput ToZip(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return stream.CanWrite
            ? new PdfZipSplitOutput(new ZipStreamPlace(stream))
            : throw new ArgumentException("The stream does not write.", nameof(stream));
    }

    /// <summary>Gives the output that writes each part into a stream <paramref name="open"/> opens for it.</summary>
    /// <param name="open">
    /// Opens the stream of a part, called once a part as its turn comes; the write closes the stream once the part is written.
    /// </param>
    /// <returns>The output.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="open"/> is null.</exception>
    public static PdfStreamSplitOutput To(Func<PdfSplitPart, Stream> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        return new PdfStreamSplitOutput(open);
    }
}
