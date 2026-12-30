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

    /// <summary>
    /// Refuses two of <paramref name="files"/> whose names the folder would hold as one. Its file system says so, not a comparison of the
    /// names: one may take <c>A.pdf</c> for <c>a.pdf</c>, or an accent in one character for the same in two, whatever the system is.
    /// </summary>
    /// <exception cref="ToolUsageException">Two have one name there.</exception>
    /// <exception cref="ToolOutputException">The folder cannot be written in.</exception>
    public void RefuseOneName(IEnumerable<string> files)
    {
        // A small file for each, in a folder of their own that goes at once.
        var names = Path.Combine(folder, $".adpdf.{Path.GetRandomFileName()}");

        try
        {
            Directory.CreateDirectory(names);

            foreach (var file in files)
            {
                var name = Path.Combine(names, Path.GetFileName(file));

                if (File.Exists(name))
                {
                    throw new ToolUsageException($"{File.ReadAllText(name)} and {file} have one name, and would be one file in {folder}.");
                }

                File.WriteAllText(name, file);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ToolOutputException($"{folder}: {exception.Message}", exception);
        }
        finally
        {
            Quietly(() => Directory.Delete(names, recursive: true));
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
            Quietly(file.Dispose);
        }

        // From the deepest up; one that something else is in is refused, and stays.
        foreach (var made in _made)
        {
            Quietly(() => Directory.Delete(made));
        }
    }

    /// <summary>Clears what the run no longer needs: what cannot be is left, and does not hide why the run ends.</summary>
    private static void Quietly(Action clear)
    {
        try
        {
            clear();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
