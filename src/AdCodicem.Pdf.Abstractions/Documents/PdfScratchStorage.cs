namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where an unpacking writes the members it has to decode, a compressed file being one no reader can seek in: one of
/// <see cref="PdfTemporaryFileScratchStorage"/>, <see cref="PdfDirectoryScratchStorage"/> and
/// <see cref="PdfStreamScratchStorage"/>.
/// </summary>
/// <remarks>What is written there is the members' content: it is removed with the plan, at the latest.</remarks>
public closed record PdfScratchStorage
{
    private protected PdfScratchStorage()
    {
    }

    /// <summary>Gets the storage of files in the system's temporary directory.</summary>
    public static PdfTemporaryFileScratchStorage TemporaryFiles { get; } = new();

    /// <summary>Gives the storage of files in <paramref name="directory"/>.</summary>
    /// <param name="directory">The directory, which exists.</param>
    /// <returns>The storage.</returns>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is null or empty.</exception>
    public static PdfDirectoryScratchStorage In(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        return new(directory);
    }

    /// <summary>Gives the storage of a stream <paramref name="openStream"/> opens for each plan that needs one, every member in it.</summary>
    /// <param name="openStream">
    /// Opens an empty stream that writes, reads, seeks and can be cut short; the plan disposes it, and with it what it holds is
    /// to go.
    /// </param>
    /// <returns>The storage.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="openStream"/> is null.</exception>
    public static PdfStreamScratchStorage From(Func<Stream> openStream)
    {
        ArgumentNullException.ThrowIfNull(openStream);
        return new(openStream);
    }
}
