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
    /// Puts the file in its place, as <see cref="Commit"/> does, and keeps the one it replaces beside it, so that <see cref="TakeBack"/>
    /// can undo it; <see cref="Settle"/> ends that.
    /// </summary>
    /// <exception cref="ToolOutputException">It cannot be put there; what is there is left as it was.</exception>
    public void CommitKeeping()
    {
        try
        {
            if (!_overwrite || !File.Exists(Output))
            {
                File.Move(_temporary, Output, overwrite: false);
                return;
            }

            var kept = Hidden();

            try
            {
                // One rename puts the new file in place of the old, which has a second name by then: there is no moment without either.
                File.Replace(_temporary, Output, kept);
                _kept = kept;
            }
            catch when (File.Exists(kept))
            {
                // Halfway: the old file has its second name, and still its own but where Windows had taken it.
                if (File.Exists(Output))
                {
                    File.Delete(kept);
                }
                else
                {
                    File.Move(kept, Output);
                }

                throw;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ToolOutputException($"{Output}: {exception.Message}", exception);
        }
    }

    /// <summary>Undoes <see cref="CommitKeeping"/>: the file it replaced is back, or there is none.</summary>
    /// <returns>Null once done, or what is left where it cannot be, and why.</returns>
    public string? TakeBack()
    {
        try
        {
            if (_kept is null)
            {
                File.Delete(Output);
            }
            else
            {
                File.Move(_kept, Output, overwrite: true);
                _kept = null;
            }

            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return _kept is null
                ? $"{Output} is left written: {exception.Message}"
                : $"{Output} is left written, and the file it replaced is {_kept}: {exception.Message}";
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

    /// <summary>Gives a name of its own beside the output. The output's is not in it: with more around it, one as long as a name may be would be refused.</summary>
    private string Hidden() => Path.Combine(_folder, $".adpdf.{Path.GetRandomFileName()}");

    /// <inheritdoc/>
    protected override Stream Open() => new FileStream(_temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1);
}
