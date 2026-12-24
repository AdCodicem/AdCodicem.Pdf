namespace AdCodicem.Pdf.IO;

/// <summary>Tells the paths a file may be written beside and moved to from those of a pipe or a device, which the move would replace.</summary>
internal static class OutputPaths
{
    /// <summary>How many links a path is followed through: what Linux follows before it refuses a path.</summary>
    private const int MaxLinks = 40;

    /// <summary>Refuses <paramref name="path"/>, a full path, where it names a pipe, a device or a descriptor of the process.</summary>
    /// <exception cref="ArgumentException"><paramref name="path"/> names no file.</exception>
    /// <exception cref="IOException">What is there, empty, cannot be opened to tell what it is.</exception>
    /// <exception cref="UnauthorizedAccessException">What is there, empty, may not be opened to tell what it is.</exception>
    public static void RefuseNoFile(string path, string parameter)
    {
        // Windows refuses to create a file beside a pipe or a device: the write fails, and nothing is lost.
        if (!OperatingSystem.IsWindows() && (NamesDescriptor(path) || IsPipeOrDevice(path)))
        {
            throw new ArgumentException("The path names a pipe, a device or a descriptor, which a file moved into its place would replace: open it, and write to the stream.", parameter);
        }
    }

    /// <summary>Whether <paramref name="path"/>, or a link it leads through, is where the system lists the descriptors of a process.</summary>
    private static bool NamesDescriptor(string path)
    {
        for (var links = 0; links <= MaxLinks; links++)
        {
            if (path.StartsWith("/dev/fd/", StringComparison.Ordinal)
                || (path.StartsWith("/proc/", StringComparison.Ordinal) && path.Contains("/fd/", StringComparison.Ordinal)))
            {
                return true;
            }

            if (new FileInfo(path).LinkTarget is not { } target)
            {
                return false;
            }

            path = Path.GetFullPath(target, Path.GetDirectoryName(path)!);
        }

        return false;
    }

    private static bool IsPipeOrDevice(string path)
    {
        // Asked first: the target of what is not there is an exception.
        if (!File.Exists(path))
        {
            return false;
        }

        var file = new FileInfo(path);
        file = file.ResolveLinkTarget(returnFinalTarget: true) as FileInfo ?? file;

        // A link to what is no longer there, which a move replaces.
        if (!file.Exists)
        {
            return false;
        }

        // Neither tells a length; .NET tells them from an empty file once opened alone.
        if (file.Length > 0)
        {
            return false;
        }

        // To read and write, which does not wait for the other end of a pipe. What does not open so may be either: the failure
        // is the save's.
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        return handle.Type != FileHandleType.RegularFile;
    }
}
