using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// Where a verb that writes a file puts it. The library will not replace the file a document reads while it holds it
/// open: an output that is the input is written beside it, under a hidden name, and moved over it by
/// <see cref="Commit"/> once the document is closed. A verb that writes the stream itself has every output written
/// beside, so that a failure halfway leaves no truncated file in its place.
/// </summary>
internal sealed class OutputFile
{
    /// <summary>How many links a path is followed through: what Linux follows before it refuses a path.</summary>
    private const int MaxLinks = 40;

    /// <summary>Places <paramref name="output"/>, the file a verb writes from <paramref name="input"/>.</summary>
    public OutputFile(string input, string output)
        : this(output, SameFile(input, output))
    {
    }

    /// <summary>Places <paramref name="output"/>, written beside its place when <paramref name="beside"/> is set.</summary>
    /// <exception cref="ToolUsageException"><paramref name="output"/> names a folder: a root, a path ending in a separator, or one that exists.</exception>
    public OutputFile(string output, bool beside)
    {
        // A root, a path ending in a separator, in . or .., or a folder that exists: no file to write there, nor a name to
        // write beside — newname/. would otherwise write newname.
        if (Path.GetFileName(output) is "" or "." or ".." || Directory.Exists(output))
        {
            throw new ToolUsageException($"{output}: names a folder, not a file to write.");
        }

        Output = output;
        InPlace = beside;
        // The output's name is not in it: with more around it, one as long as a name may be would be refused.
        WritePath = beside
            ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!, $".adpdf.{Path.GetRandomFileName()}")
            : output;
    }

    /// <summary>The file the caller named.</summary>
    public string Output { get; }

    /// <summary>Whether the output is written beside its place, then moved into it.</summary>
    public bool InPlace { get; }

    /// <summary>The file the library writes: the output, or a file beside it.</summary>
    public string WritePath { get; }

    /// <summary>
    /// Writes the output through <paramref name="write"/>, and moves it into its place once whole; whatever stops it, no file is left
    /// beside the output, which is as it was.
    /// </summary>
    /// <exception cref="ToolOutputException">The file cannot be written.</exception>
    public TResult Write<TResult>(Func<Stream, TResult> write)
    {
        TResult result;

        try
        {
            using var stream = new FileStream(WritePath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            result = write(stream);
        }
        catch (Exception exception)
        {
            Discard();

            // .NET on Linux throws an ArgumentOutOfRangeException for a file longer than its file system holds.
            if (exception is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException or NotSupportedException or PdfWriteException)
            {
                throw new ToolOutputException($"{Output}: {exception.WithoutParameter()}", exception);
            }

            throw;
        }

        Commit();
        return result;
    }

    /// <summary>Deletes the file written beside the output, after a failure; the output is left as it was.</summary>
    public void Discard()
    {
        // The failure being reported may be that the directory is missing: what was not written is not deleted.
        if (InPlace && File.Exists(WritePath))
        {
            File.Delete(WritePath);
        }
    }

    /// <summary>Moves the file written beside the output into its place, once the input is closed.</summary>
    /// <exception cref="ToolOutputException">The move failed; the file written is deleted.</exception>
    public void Commit()
    {
        if (!InPlace)
        {
            return;
        }

        try
        {
            File.Move(WritePath, Output, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            File.Delete(WritePath);
            throw new ToolOutputException($"{Output}: {exception.Message}", exception);
        }
    }

    /// <summary>
    /// Whether <paramref name="first"/> and <paramref name="second"/> name the same file, as their full paths say once every link
    /// in them, of a folder or of the file, is followed.
    /// </summary>
    internal static bool SameFile(string first, string second) => string.Equals(
        Followed(first),
        Followed(second),
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>
    /// Refuses to write a PDF over a file that is none (<see cref="IsAnotherFile"/>), <paramref name="remedy"/> saying how to
    /// write the command line: a shell that expands <c>-o *.jpg</c> names the first file as the output, and as none to read.
    /// </summary>
    /// <exception cref="ToolUsageException">There is such a file.</exception>
    internal static void RefuseAnotherFile(string path, string remedy = "Name the PDF file to write after -o.")
    {
        if (IsAnotherFile(path))
        {
            throw new ToolUsageException($"{path}: exists and does not read as a PDF file, which the document would replace. {remedy}");
        }
    }

    /// <summary>
    /// Whether <paramref name="path"/> is a file that holds something, and no PDF header where a reader looks for one, in its first
    /// 1,024 bytes: an image of any format, supported or not, or any file to attach. One that cannot be read counts as such, since replacing a file
    /// asks no right on it.
    /// </summary>
    private static bool IsAnotherFile(string path)
    {
        try
        {
            if (new FileInfo(path) is not { Exists: true, Length: > 0 })
            {
                return false;
            }

            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> start = stackalloc byte[1024];
            return start[..file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false)].IndexOf("%PDF-"u8) < 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>Gives the full path of <paramref name="path"/> with its links followed: <see cref="MaxLinks"/> at most, since links can turn in a circle.</summary>
    private static string Followed(string path)
    {
        var rest = Path.GetFullPath(path);
        var followed = Path.GetPathRoot(rest)!;
        rest = rest[followed.Length..];
        var links = 0;

        while (rest.Length > 0)
        {
            var end = rest.IndexOf(Path.DirectorySeparatorChar);
            var next = Path.Combine(followed, end < 0 ? rest : rest[..end]);
            rest = end < 0 ? string.Empty : rest[(end + 1)..];

            if (links < MaxLinks && LinkTarget(next) is { } target)
            {
                // The target may hold links of its own: it is walked from its root.
                links++;
                rest = Path.GetFullPath(Path.Combine(followed, target, rest));
                followed = Path.GetPathRoot(rest)!;
                rest = rest[followed.Length..];
            }
            else
            {
                followed = next;
            }
        }

        return followed;
    }

    private static string? LinkTarget(string path)
    {
        try
        {
            return new FileInfo(path).LinkTarget;
        }
        // What cannot be looked at is compared by its name.
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
