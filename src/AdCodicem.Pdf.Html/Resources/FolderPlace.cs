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

    /// <summary>The attributes of what is not there.</summary>
    private const FileAttributes NotThere = (FileAttributes)(-1);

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
                Path.GetFullPath($"{(file.Drive.Length > 0 ? file.Drive : "/")}{string.Join(Path.DirectorySeparatorChar, file.Names)}") is var full && IsUnder(_root, full, PathComparison)
                    ? Open(full)
                    : new ResourceElsewhere(),
            FileAddress or OtherAddress or DataAddress or RefusedAddress or UnreadableAddress => new ResourceElsewhere(),
        };

    private static string WithSeparator(string folder) => Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;

    private static bool IsUnder(string folder, string file, StringComparison comparison) => file.Length > folder.Length && file.StartsWith(folder, comparison);

    private PlaceAnswer Open(string file)
    {
        if (!IsUnder(_root, file, PathComparison))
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
            return Followed(WithSeparator(Follow(_root)), file[_root.Length..]);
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

    /// <summary>Opens a file of the folder.</summary>
    /// <param name="folder">The folder, with no link left in its path.</param>
    /// <param name="file">The file, from the folder: on Windows, one beside it may differ from it by its case alone.</param>
    private PlaceAnswer Followed(string folder, string file)
    {
        var target = Follow(folder, file);

        if (!IsUnder(folder, target, StringComparison.Ordinal))
        {
            return new HtmlResourceRefused("A link leads out of the folder allowed.");
        }

        var stream = open(target);

        var isGiven = false;

        try
        {
            isGiven = stream.SafeFileHandle.Type == FileHandleType.RegularFile && IsUnder(folder, PathOpened(stream.SafeFileHandle) ?? SamePath(folder, file, target), StringComparison.Ordinal);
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
    private static string SamePath(string folder, string file, string target) => Follow(folder, file) is var again && again.Equals(target, StringComparison.Ordinal) ? again : string.Empty;

    /// <summary>Gives the path of the folder allowed with every link in it followed. All it goes through is the application's, and may be closed to it.</summary>
    private static string Follow(string root) => Follow(Path.GetPathRoot(root)!, root[Path.GetPathRoot(root)!.Length..], string.Empty);

    /// <summary>Gives the path of a file under a folder with every link in it followed.</summary>
    private static string Follow(string folder, string file)
    {
        var from = Path.TrimEndingDirectorySeparator(folder);
        var target = Follow(from, file, folder);

        // A link may write the folder in another case, or name one beside it where Windows tells the two apart: the file is the one the folder allowed has.
        return !IsUnder(folder, target, StringComparison.Ordinal) && IsUnder(folder, target, PathComparison) ? Follow(from, target[folder.Length..], folder) : target;
    }

    /// <summary>Follows the links of a path.</summary>
    /// <param name="followed">Where the path starts, with no link left in it.</param>
    /// <param name="rest">The path, from there.</param>
    /// <param name="folder">The folder allowed, with its separator, when the path is that of a file under it; empty when it is the folder's own.</param>
    /// <exception cref="IOException">There are more links than a system follows: they turn in a circle; or one does not say where it leads.</exception>
    /// <exception cref="UnauthorizedAccessException">A link does not say where it leads.</exception>
    /// <exception cref="DirectoryNotFoundException">The path goes through what is no folder.</exception>
    private static string Follow(string followed, string rest, string folder)
    {
        var start = 0;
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

            // What is elsewhere may be closed to the application, and leads to a file under the folder or to none: only what is there is held to say what it is.
            var isHostile = folder.Length > 0 && IsUnder(folder, next, StringComparison.Ordinal);

            if (isHostile && OperatingSystem.IsWindows() && name[^1] is (' ' or '.'))
            {
                // What is asked of such a name is asked of the one without its end, which is another.
                throw new DirectoryNotFoundException();
            }

            if (TargetOf(next, isHostile) is { } target)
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

    /// <summary>Gives what a link holds; null for what is none.</summary>
    /// <param name="path">What may be a link.</param>
    /// <param name="isHostile">Whether somebody else than the application may have put it there: it is then held to say whether it is one.</param>
    private static string? TargetOf(string path, bool isHostile)
    {
        var file = new FileInfo(path);

        if (file.LinkTarget is { } target)
        {
            // The disk mounted in a folder, which the runtime gives without what makes a full path of it.
            return OperatingSystem.IsWindows() && target.StartsWith("Volume{", StringComparison.OrdinalIgnoreCase) ? @"\\?\" + target : target;
        }

        // A link closed to the application has no target here either, and the system follows it all the same. Windows has files of other kinds under the same
        // attribute, as those it deduplicates: asked again, the first throws, and these do not.
        if (isHostile && file.Attributes is not NotThere and var attributes && attributes.HasFlag(FileAttributes.ReparsePoint)
            && File.ResolveLinkTarget(path, returnFinalTarget: false) is not null)
        {
            throw new IOException("A link was put there as it was looked at.");
        }

        return null;
    }
}
