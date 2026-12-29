using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// Where a verb that writes one file puts it: a file, written beside its place and moved into it once whole
/// (<see cref="ReplacedOutput"/>), or a pipe, a device or a descriptor of the process, which is written into
/// (<see cref="StreamedOutput"/>). Disposed without <see cref="Commit"/>, it leaves no file.
/// </summary>
internal abstract class OutputFile(string output) : IDisposable
{
    /// <summary>The <c>--overwrite</c> of a verb that may write over any document it reads.</summary>
    public static ToolOption Overwrite { get; } = OverwriteBut("a document the verb reads needs no asking");

    /// <summary>
    /// Gives the <c>--overwrite</c> of a verb whose help says of the files it reads what <paramref name="inputs"/> does, and
    /// starts with <paramref name="replace"/>, which names the actions that take it where some do not.
    /// </summary>
    public static ToolOption OverwriteBut(string inputs, string replace = "Replace") =>
        new("--overwrite", $"{replace} OUT where it is a file that exists; {inputs}.");

    /// <summary>How many links a path is followed through: what Linux follows before it refuses a path.</summary>
    private const int MaxLinks = 40;

    /// <summary>What the caller named.</summary>
    public string Output { get; } = output;

    /// <summary>Where a save holds what is too long for memory.</summary>
    public abstract string TemporaryDirectory { get; }

    /// <summary>
    /// Places <paramref name="output"/>. A file that exists is refused unless it is one of <paramref name="inputs"/>, an edit
    /// in place, or <paramref name="arguments"/> hold <see cref="Overwrite"/>. Where it is the standard output, what
    /// <paramref name="console"/> reports goes to the standard error from now on. A named pipe is opened here, which waits for
    /// its reader.
    /// </summary>
    /// <exception cref="ToolUsageException"><paramref name="output"/> names a folder, a block device, or a file it may not replace.</exception>
    /// <exception cref="ToolOutputException">What is there cannot be opened to be written.</exception>
    public static OutputFile For(string output, ToolArguments arguments, ToolConsole console, params ReadOnlySpan<string> inputs)
    {
        return Streamed(output, console) is { } streamed ? streamed : Placed(output, arguments, inputs);
    }

    /// <summary>Places <paramref name="output"/>, a file whatever is there, as <see cref="For"/> does.</summary>
    /// <exception cref="ToolUsageException"><paramref name="output"/> names a folder, or a file it may not replace.</exception>
    public static ReplacedOutput Placed(string output, ToolArguments arguments, params ReadOnlySpan<string> inputs)
    {
        ReplacedOutput.RefuseFolder(output);
        var overwrite = arguments.Has(Overwrite.Name);

        foreach (var input in inputs)
        {
            overwrite = overwrite || SameFile(input, output);
        }

        // A link to nothing exists too: .NET says so of an entry of the folder, which the document would replace.
        return overwrite || !File.Exists(output)
            ? new ReplacedOutput(output, overwrite)
            : throw new ToolUsageException($"{output}: exists. Pass {Overwrite.Name} to replace it, or name another file after -o.");
    }

    /// <summary>
    /// Opens <paramref name="output"/> where it is no file of a folder but a descriptor, a pipe or a device, and gives null
    /// otherwise.
    /// </summary>
    /// <exception cref="ToolUsageException"><paramref name="output"/> names a block device.</exception>
    /// <exception cref="ToolOutputException">What is there cannot be opened to be written.</exception>
    public static StreamedOutput? Streamed(string output, ToolConsole console)
    {
        try
        {
            var descriptor = DescriptorOf(output);

            if (descriptor is { } number && !IsInherited(number))
            {
                throw new ToolOutputException($"{output}: no such descriptor is open.");
            }

            // Windows refuses to write beside a pipe or a device, before anything is lost.
            if (descriptor is null && (OperatingSystem.IsWindows() || !IsPerhapsNoFile(output)))
            {
                return null;
            }

            // Opened once, and kept: a reader that waits at a named pipe is let go when the first writer closes it.
            var stream = descriptor switch
            {
                1 => console.TakeOutput(),
                { } other => Of(other),
                null => new FileStream(output, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, bufferSize: 1),
            };
            var type = stream is FileStream file ? file.SafeFileHandle.Type : FileHandleType.Unknown;

            // An empty file is one to replace; the shell opened a descriptor's to be written into.
            if (descriptor is null && type == FileHandleType.RegularFile)
            {
                stream.Dispose();
                return null;
            }

            // A document written over a disk is nobody's intent.
            if (type == FileHandleType.BlockDevice)
            {
                stream.Dispose();
                throw new ToolUsageException($"{output}: is a block device, which the document would overwrite.");
            }

            return new StreamedOutput(output, stream);
        }
        // A link that leads nowhere: an entry of its folder, as a file is.
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new ToolOutputException($"{output}: {exception.WithoutParameter()}", exception);
        }
    }

    /// <summary>
    /// The descriptor numbered <paramref name="descriptor"/> as a stream, which leaves it open: written from where it stands, not
    /// reopened, so that a file the shell opened to append to is appended to.
    /// </summary>
    public static FileStream Of(int descriptor) => new(new SafeFileHandle(descriptor, ownsHandle: false), FileAccess.Write, bufferSize: 1);

    /// <summary>Writes the output through <paramref name="write"/>, which the stream tells its length to; <see cref="Commit"/> puts it in its place.</summary>
    /// <exception cref="ToolOutputException">The output cannot be written.</exception>
    public TResult Write<TResult>(Func<Stream, TResult> write)
    {
        return Guarded(() =>
        {
            using var stream = Open();
            var result = write(stream);
            stream.Flush();
            return result;
        });
    }

    /// <summary>
    /// Writes the output through <paramref name="toPath"/> where it is a file, and through <paramref name="toStream"/> otherwise:
    /// for what the library writes in less memory to a path.
    /// </summary>
    /// <exception cref="ToolOutputException">The output cannot be written.</exception>
    public abstract TResult Write<TResult>(Func<string, TResult> toPath, Func<Stream, TResult> toStream);

    /// <summary>Puts what was written in its place, once every input is closed.</summary>
    /// <exception cref="ToolOutputException">It cannot be put there; what is there is left as it was.</exception>
    public abstract void Commit();

    /// <inheritdoc/>
    public abstract void Dispose();

    /// <summary>Opens the stream the output is written to, once, and closes.</summary>
    protected abstract Stream Open();

    /// <summary>Runs <paramref name="write"/>, what stops the output turned into the exit code's exception.</summary>
    protected TResult Guarded<TResult>(Func<TResult> write)
    {
        try
        {
            return write();
        }
        // .NET on Linux throws an ArgumentOutOfRangeException for a file longer than its file system holds.
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or PdfWriteException)
        {
            throw new ToolOutputException($"{Output}: {exception.WithoutParameter()}", exception);
        }
    }

    /// <summary>
    /// Whether <paramref name="first"/> and <paramref name="second"/> name the same file, as their full paths say once every link
    /// in them, of a folder or of the file, is followed.
    /// </summary>
    internal static bool SameFile(string first, string second) => PathComparer.Equals(Followed(first), Followed(second));

    /// <summary>Compares two paths as the system's own file systems do by default.</summary>
    internal static StringComparer PathComparer { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>
    /// Whether <paramref name="path"/> may be a pipe or a device: it is there and tells no length, as they do and an empty file
    /// does. .NET tells the three apart once opened alone.
    /// </summary>
    private static bool IsPerhapsNoFile(string path)
    {
        // Asked first: the target of what is not there is an exception.
        if (!File.Exists(path))
        {
            return false;
        }

        var file = new FileInfo(path);
        file = file.ResolveLinkTarget(returnFinalTarget: true) as FileInfo ?? file;
        // What a descriptor of another process is tied to has a name that leads nowhere.
        return file is { Exists: false } or { Length: 0 };
    }

    /// <summary>
    /// The number of the descriptor of this process <paramref name="path"/> names, whatever it is tied to, or null:
    /// <c>/dev/stdout</c>, <c>/dev/fd/3</c>, or what a shell gives for <c>&gt;(command)</c>. Windows has no such name.
    /// </summary>
    private static int? DescriptorOf(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }

        var followed = Followed(path, toDescriptor: true);
        return IsDescriptor(followed) ? int.Parse(Path.GetFileName(followed.AsSpan()), NumberStyles.None, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Whether <paramref name="path"/>, but for its last name its links followed, is where the system lists this process's descriptors.</summary>
    private static bool IsDescriptor(string path) =>
        int.TryParse(Path.GetFileName(path.AsSpan()), NumberStyles.None, CultureInfo.InvariantCulture, out _)
        && Path.GetDirectoryName(path) is { } folder
        && (folder == "/dev/fd"
            // /proc/self/fd, or, of one of its threads, /proc/self/task/12/fd.
            || (folder.EndsWith("/fd", StringComparison.Ordinal) && folder.StartsWith(string.Create(CultureInfo.InvariantCulture, $"/proc/{Environment.ProcessId}/"), StringComparison.Ordinal)));

    /// <summary>
    /// Whether <paramref name="descriptor"/> was given to the process: .NET opens its own, each closed in what the process would
    /// run, and takes the first numbers free, the standard output's where that was closed. Only Linux says so.
    /// </summary>
    private static bool IsInherited(int descriptor)
    {
        const int CloseOnExec = 0x80000;
        var path = string.Create(CultureInfo.InvariantCulture, $"/proc/self/fdinfo/{descriptor}");

        if (!OperatingSystem.IsLinux())
        {
            return true;
        }

        if (!File.Exists(path))
        {
            return false;
        }

        foreach (var line in File.ReadLines(path))
        {
            if (line.StartsWith("flags:", StringComparison.Ordinal))
            {
                return (Convert.ToInt32(line["flags:".Length..].Trim(), 8) & CloseOnExec) == 0;
            }
        }

        return true;
    }

    /// <summary>
    /// Gives the full path of <paramref name="path"/> with its links followed: <see cref="MaxLinks"/> at most, since links can turn in
    /// a circle; and, <paramref name="toDescriptor"/> set, no further than a descriptor, which is a link to what it is tied to.
    /// </summary>
    private static string Followed(string path, bool toDescriptor = false)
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

            if (links < MaxLinks && !(toDescriptor && IsDescriptor(next)) && LinkTarget(next) is { } target)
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
