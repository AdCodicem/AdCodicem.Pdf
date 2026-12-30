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
    private string? _kept;

    /// <summary>Places <paramref name="output"/>, no folder (<see cref="RefuseFolder"/>), which replaces a file that exists by then only where <paramref name="overwrite"/> is set.</summary>
    public ReplacedOutput(string output, bool overwrite)
        : base(output)
    {
        _overwrite = overwrite;
        _folder = Path.GetDirectoryName(Path.GetFullPath(output))!;
        _temporary = Hidden();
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

    /// <summary>
    /// Puts the file in its place, as <see cref="Commit"/> does, and keeps the one it replaces, a link as a link, beside it, so that
    /// <see cref="TakeBack"/> can undo it; <see cref="Settle"/> ends that.
    /// </summary>
    /// <exception cref="ToolOutputException">It cannot be put there; what is there is left as it was, or the message says where it is.</exception>
    public void CommitKeeping()
    {
        try
        {
            // Two renames, which every file system has, and which move a link itself: File.Replace links the file to its second name, which
            // some file systems cannot, and which on others would follow the link.
            if (_overwrite && File.Exists(Output))
            {
                var kept = Hidden();
                File.Move(Output, kept);
                _kept = kept;
            }

            File.Move(_temporary, Output, overwrite: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            var left = _kept is null ? null : PutBack(overwrite: false);
            throw new ToolOutputException($"{Output}: {exception.Message}{(left is null ? string.Empty : $" The file it was to replace is {_kept}: {left}")}", exception);
        }
    }

    /// <summary>Undoes <see cref="CommitKeeping"/>: the file it replaced is back, or there is none.</summary>
    /// <returns>Null once done, or what is left where it cannot be, and why.</returns>
    public string? TakeBack()
    {
        if (_kept is not null)
        {
            return PutBack(overwrite: true) is { } reason ? $"{Output} is left written, and the file it replaced is {_kept}: {reason}" : null;
        }

        try
        {
            File.Delete(Output);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"{Output} is left written: {exception.Message}";
        }
    }

    /// <summary>Lets go of the file <see cref="CommitKeeping"/> kept.</summary>
    /// <returns>Null once done, or where the file is left where it cannot be deleted, and why.</returns>
    public string? Settle()
    {
        try
        {
            if (_kept is not null)
            {
                File.Delete(_kept);
                _kept = null;
            }

            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"{Output} is written, and the file it replaced is left as {_kept}: {exception.Message}";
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

    /// <summary>Gives the file kept its name again, in place of what has it only where <paramref name="overwrite"/> is set: the one written, not another program's.</summary>
    /// <returns>Null once done, or why it cannot be.</returns>
    private string? PutBack(bool overwrite)
    {
        try
        {
            File.Move(_kept!, Output, overwrite);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }
    }

    /// <summary>Gives a name of its own beside the output. The output's is not in it: with more around it, one as long as a name may be would be refused.</summary>
    private string Hidden() => Path.Combine(_folder, $".adpdf.{Path.GetRandomFileName()}");

    /// <inheritdoc/>
    protected override Stream Open() => new FileStream(_temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1);
}
