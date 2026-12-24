namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where the parts of one split go, one at a time: opened, written, then completed. A target closed without its last call to
/// <see cref="FinishAsync"/> leaves nothing that reads as whole and is not.
/// </summary>
internal abstract class SplitTarget
{
    /// <summary>Opens the stream of <paramref name="part"/>.</summary>
    public abstract ValueTask<Stream> OpenAsync(PdfSplitPart part, bool async, CancellationToken cancellationToken);

    /// <summary>Closes the stream of <paramref name="part"/>, written whole.</summary>
    public abstract ValueTask CompleteAsync(PdfSplitPart part, Stream stream, bool async);

    /// <summary>Closes the stream of a part whose write failed.</summary>
    public abstract ValueTask AbandonAsync(Stream stream, bool async);

    /// <summary>Ends the output, every part written.</summary>
    public virtual ValueTask FinishAsync(bool async) => default;

    /// <summary>Releases what the output holds, after a write that failed as after one that ended.</summary>
    public virtual ValueTask CloseAsync(bool async) => default;

    /// <summary>
    /// Makes the target <paramref name="output"/> names, once every part's name is found free there: nothing is written where
    /// one is not.
    /// </summary>
    /// <exception cref="ArgumentException">The output names the document's own file.</exception>
    /// <exception cref="IOException">A file is there already, and the output does not overwrite.</exception>
    public static SplitTarget Of(PdfSplitOutput output, PdfSplitPlan plan) => output switch
    {
        PdfFolderSplitOutput folder => new FolderSplitTarget(folder, plan),
        PdfZipSplitOutput zip => zip.Place switch
        {
            ZipFilePlace file => new ZipSplitTarget(file, plan.Document, nameof(output)),
            ZipStreamPlace stream => new ZipSplitTarget(stream.Stream),
        },
        PdfStreamSplitOutput streams => new StreamSplitTarget(streams.Open),
    };

    /// <summary>Refuses <paramref name="path"/> where a file is there and is not to be replaced, or is one the document reads.</summary>
    protected static void Free(string path, bool overwrite, PdfDocument document, string parameter)
    {
        if (document.Reads(path))
        {
            throw new ArgumentException($"The output names '{path}', a file the document is read from: give another place.", parameter);
        }

        if (Directory.Exists(path) || (!overwrite && File.Exists(path)))
        {
            throw new IOException($"'{path}' exists already: nothing was written.");
        }
    }

    /// <summary>Gives a temporary name in <paramref name="folder"/>, of its own length whatever the name it stands for.</summary>
    protected static string Temporary(string folder) => Path.Combine(folder, $".{Guid.NewGuid():N}.tmp");

    /// <summary>Makes the file <paramref name="path"/>, which does not exist.</summary>
    protected static FileStream Create(string path, bool async) =>
        new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1, async ? FileOptions.SequentialScan | FileOptions.Asynchronous : FileOptions.SequentialScan);

    /// <summary>Closes <paramref name="stream"/>, through its asynchronous writes where the split is asynchronous.</summary>
    protected static async ValueTask Close(Stream stream, bool async)
    {
        if (async)
        {
            await stream.DisposeAsync().ConfigureAwait(false);
        }
        else
        {
            stream.Dispose();
        }
    }

    /// <summary>Deletes a temporary file, which stays where another process holds it: what failed before is what matters.</summary>
    protected static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
