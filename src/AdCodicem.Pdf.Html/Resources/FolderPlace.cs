using Microsoft.Win32.SafeHandles;

namespace AdCodicem.Pdf.Html.Resources;

/// <summary>The files under a folder (<see cref="HtmlFolderPlace"/>), and none that is not, whatever an address or a link says.</summary>
/// <remarks>
/// <para>
/// A file is under the folder by its full path, then again by where its links lead, and it is that last path that is opened. Somebody who writes in the folder
/// may put a link in the place of one of its folders in between: where the file opened is, is asked of Linux, which knows; elsewhere the links are followed again,
/// and must lead where they did.
/// </para>
/// <para>What is in the folder is the application's choice: a pipe there is waited for, as any file is.</para>
/// </remarks>
/// <param name="path">The folder, as the application gives it.</param>
/// <param name="open">Opens a file to read it; a test changes the folder before it does.</param>
internal sealed class FolderPlace(string path, Func<string, FileStream> open) : IResourcePlace
{
    /// <summary>How many links a path is followed through: as many as Linux follows before it refuses a path.</summary>
    private const int MaxLinks = 40;

    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly string _root = WithSeparator(Path.GetFullPath(path));

    /// <summary>Makes a place of a folder.</summary>
    /// <param name="path">The folder.</param>
    public FolderPlace(string path)
        : this(path, static file => new FileStream(file, new FileStreamOptions { Options = FileOptions.Asynchronous | FileOptions.SequentialScan }))
    {
    }

    /// <inheritdoc/>
    public ValueTask<PlaceAnswer> AskAsync(ResourceAddress address, HtmlResourceRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return ValueTask.FromResult(Find(address));
        }
        catch (PathTooLongException)
        {
            // Windows says so of a path, where Linux finds no file.
            return ValueTask.FromResult<PlaceAnswer>(new HtmlResourceMissing());
        }
    }

    private PlaceAnswer Find(ResourceAddress address) =>
        address switch
        {
            PlacedAddress placed => Open(Path.GetFullPath(Path.Join(_root, string.Join(Path.DirectorySeparatorChar, placed.Names)))),
            FileAddress file when file.Drive.Length > 0 == OperatingSystem.IsWindows() =>
                Path.GetFullPath($"{(file.Drive.Length > 0 ? file.Drive : "/")}{string.Join(Path.DirectorySeparatorChar, file.Names)}") is var full && IsUnder(_root, full)
                    ? Open(full)
                    : new ResourceElsewhere(),
            FileAddress or OtherAddress or DataAddress or RefusedAddress or UnreadableAddress => new ResourceElsewhere(),
        };

    private static string WithSeparator(string folder) => Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;

    private static bool IsUnder(string folder, string file) => file.Length > folder.Length && file.StartsWith(folder, PathComparison);

    private PlaceAnswer Open(string file)
    {
        if (!IsUnder(_root, file))
        {
            return new HtmlResourceRefused("Its path leads out of the folder allowed.");
        }

        // Asked first: what is not there has no links to follow, and a path too long is not there.
        if (!File.Exists(file))
        {
            return new HtmlResourceMissing();
        }

        try
        {
            return Followed(WithSeparator(Follow(_root)), file);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return new HtmlResourceMissing();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new HtmlResourceFailed("The file could not be opened.");
        }
    }

    private PlaceAnswer Followed(string folder, string file)
    {
        var target = Follow(file);

        if (!IsUnder(folder, target))
        {
            return new HtmlResourceRefused("A link leads out of the folder allowed.");
        }

        var stream = open(target);

        var isGiven = false;

        try
        {
            isGiven = stream.SafeFileHandle.Type == FileHandleType.RegularFile && IsUnder(folder, PathOpened(stream.SafeFileHandle) ?? SamePath(file, target));
        }
        finally
        {
            if (!isGiven)
            {
                stream.Dispose();
            }
        }

        if (isGiven)
        {
            return new HtmlResourceContent(stream);
        }

        return new HtmlResourceRefused("What was opened is not a file under the folder allowed.");
    }

    /// <summary>Gives where the file opened is, as Linux says it; null where nothing does.</summary>
    private static string? PathOpened(SafeFileHandle handle) =>
        OperatingSystem.IsLinux() ? new FileInfo($"/proc/self/fd/{handle.DangerousGetHandle()}").LinkTarget : null;

    /// <summary>Gives where the links of a path lead, where they still lead to <paramref name="target"/>; otherwise nowhere.</summary>
    private static string SamePath(string file, string target) => Follow(file) is var again && again.Equals(target, PathComparison) ? again : string.Empty;

    /// <summary>Gives a full path with every link in it followed.</summary>
    /// <exception cref="IOException">There are more links than a system follows: they turn in a circle.</exception>
    /// <exception cref="DirectoryNotFoundException">The path goes through what is no folder.</exception>
    private static string Follow(string full)
    {
        var followed = Path.GetPathRoot(full)!;
        var (rest, start) = (full, followed.Length);
        var links = 0;

        while (start < rest.Length)
        {
            var end = rest.IndexOf(Path.DirectorySeparatorChar, start);
            var name = end < 0 ? rest[start..] : rest[start..end];
            start = end < 0 ? rest.Length : end + 1;

            if (name is "" or ".")
            {
                continue;
            }

            if (name is "..")
            {
                // It goes up from where the link before it led, not from where that link is.
                followed = Path.GetDirectoryName(followed) ?? followed;
                continue;
            }

            var next = Path.Join(followed, name);

            if (new FileInfo(next).LinkTarget is { } target)
            {
                if (++links > MaxLinks)
                {
                    throw new IOException("The path has too many links.");
                }

                // The target may have links of its own, and steps, which Windows alone takes by their text before it follows any.
                target = OperatingSystem.IsWindows() ? Path.GetFullPath(target, followed) : target;
                rest = end < 0 ? target : $"{target}{Path.DirectorySeparatorChar}{rest.AsSpan(start)}";
                followed = Path.IsPathRooted(target) ? Path.GetPathRoot(target)! : followed;
                start = Path.IsPathRooted(target) ? followed.Length : 0;
            }
            else if (end >= 0 && !OperatingSystem.IsWindows() && !Directory.Exists(next))
            {
                // What is a step of a path is a folder, even where the next one goes back up: no system goes through a file.
                throw new DirectoryNotFoundException();
            }
            else
            {
                followed = next;
            }
        }

        return followed;
    }
}
