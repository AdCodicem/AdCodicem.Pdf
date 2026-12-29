namespace AdCodicem.Pdf.Cli;

/// <summary>
/// Files that take their places together or not at all: each is written beside its own, and all are named once the last is whole. Where one
/// cannot be, those named before it are taken back, and the files they replaced put back. Disposed without <see cref="Commit"/>, it leaves
/// none, nor the folder it made.
/// </summary>
/// <param name="folder">Where the files go, made if missing.</param>
internal sealed class OutputSet(string folder) : IDisposable
{
    private readonly List<OutputFile> _files = [];
    private readonly List<string> _made = [];

    /// <summary>Makes the folder, if it is missing.</summary>
    /// <exception cref="ToolUsageException">It is a file.</exception>
    /// <exception cref="ToolOutputException">It cannot be made.</exception>
    public void MakeFolder()
    {
        if (File.Exists(folder))
        {
            throw new ToolUsageException($"{folder}: is a file, not a folder to write in.");
        }

        for (var missing = Path.GetFullPath(folder); missing is not null && !Directory.Exists(missing); missing = Path.GetDirectoryName(missing))
        {
            _made.Add(missing);
        }

        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ToolOutputException($"{folder}: {exception.Message}", exception);
        }
    }

    /// <summary>Adds <paramref name="file"/>, disposed with the set.</summary>
    public void Add(OutputFile file) => _files.Add(file);

    /// <summary>Puts every file in its place, or none, once every input is closed.</summary>
    /// <param name="notes">Where a file replaced that cannot be deleted is told.</param>
    /// <exception cref="ToolOutputException">One cannot be put there; the message says what could not be taken back, if anything.</exception>
    public void Commit(TextWriter notes)
    {
        var named = new Stack<ReplacedOutput>();

        foreach (var file in _files)
        {
            if (file is not ReplacedOutput replaced)
            {
                file.Commit();
                continue;
            }

            try
            {
                replaced.CommitKeeping();
                named.Push(replaced);
            }
            catch (ToolOutputException exception)
            {
                string[] left = [.. named.Select(static file => file.TakeBack()).OfType<string>()];
                throw new ToolOutputException(string.Join(" ", [exception.Message, .. left]), exception);
            }
        }

        _made.Clear();

        foreach (var file in named)
        {
            if (file.Settle() is { } left)
            {
                notes.WriteLine($"adpdf: {left.Printable()}");
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var file in _files)
        {
            file.Dispose();
        }

        // From the deepest up, each only while nothing else is in it.
        foreach (var made in _made)
        {
            if (Directory.Exists(made) && !Directory.EnumerateFileSystemEntries(made).Any())
            {
                Directory.Delete(made);
            }
        }
    }
}
