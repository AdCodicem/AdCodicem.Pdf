namespace AdCodicem.Pdf.Cli;

/// <summary>
/// A file, written beside its place under a hidden name and moved into it by <see cref="Commit"/>: the library will not replace
/// the file a document reads while it holds it open, and a failure halfway leaves no truncated file.
/// </summary>
internal sealed class ReplacedOutput : OutputFile
{
    private readonly string _folder;
    private readonly string _temporary;
    private readonly bool _overwrite;

    /// <summary>Places <paramref name="output"/>, no folder (<see cref="RefuseFolder"/>), which replaces a file that exists by then only where <paramref name="overwrite"/> is set.</summary>
    public ReplacedOutput(string output, bool overwrite)
        : base(output)
    {
        _overwrite = overwrite;
        _folder = Path.GetDirectoryName(Path.GetFullPath(output))!;
        // The output's name is not in it: with more around it, one as long as a name may be would be refused.
        _temporary = Path.Combine(_folder, $".adpdf.{Path.GetRandomFileName()}");
    }

    /// <summary>Refuses a root, a path ending in a separator, in . or .., or a folder that exists: there is no file to write there.</summary>
    /// <exception cref="ToolUsageException"><paramref name="output"/> names one.</exception>
    public static void RefuseFolder(string output)
    {
        // Nor a name to write beside: newname/. would otherwise write newname.
        if (Path.GetFileName(output) is "" or "." or ".." || Directory.Exists(output))
        {
            throw new ToolUsageException($"{output}: names a folder, not a file to write.");
        }
    }

    /// <inheritdoc/>
    public override string TemporaryDirectory => _folder;

    /// <inheritdoc/>
    public override TResult Write<TResult>(Func<string, TResult> toPath, Func<Stream, TResult> toStream) => Guarded(() => toPath(_temporary));

    /// <inheritdoc/>
    public override void Commit()
    {
        try
        {
            File.Move(_temporary, Output, _overwrite);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ToolOutputException($"{Output}: {exception.Message}", exception);
        }
    }

    /// <inheritdoc/>
    public override void Dispose()
    {
        // Moved, or never made: a missing folder is one reason to be here.
        if (File.Exists(_temporary))
        {
            File.Delete(_temporary);
        }
    }

    /// <inheritdoc/>
    protected override Stream Open() => new FileStream(_temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1);
}
