using System.Text.Json;

namespace AdCodicem.Pdf.Cli;

/// <summary>Reads the JSON file a verb's <c>--plan</c> names, or the bill of <c>qrbill</c>, which is received like any other: bounded, and refused with the place of what is wrong.</summary>
internal static class PlanFile
{
    /// <summary>Reads a plan out of its JSON.</summary>
    /// <param name="reader">What reads its values.</param>
    /// <param name="root">The plan.</param>
    /// <param name="folder">The folder a relative path is found from, or null for the working directory.</param>
    public delegate TPlan Reading<out TPlan>(PlanReader reader, JsonElement root, string? folder);

    /// <summary>
    /// The longest plan read: a plan names files and options, a few kilobytes for a case file of hundreds of parts; a larger
    /// file is not one.
    /// </summary>
    public const int MaxLength = 1024 * 1024;

    // A merge's plan nests four levels deep at most; a stamp's eight: the plan, its marks, a mark, its elements, one, its style, its font, the families.
    private static readonly PlanBounds Bounds = new(MaxLength, 8);

    /// <summary>Reads the plan at <paramref name="path"/>, as <see cref="Read{TPlan}(Stream, string, string, Reading{TPlan}, string, PlanBounds?)"/> does.</summary>
    /// <exception cref="ToolInputException">The plan cannot be read: missing, unreadable, or longer than its bounds let it be.</exception>
    /// <exception cref="ToolUsageException">The plan is not JSON, holds a string that is no text, or does not follow its schema.</exception>
    public static TPlan Read<TPlan>(string path, string schema, Reading<TPlan> read, string what = "plan", PlanBounds? bounds = null)
    {
        FileStream file;

        try
        {
            file = File.OpenRead(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new ToolInputException($"{path}: {exception.Message}", exception);
        }

        using (file)
        {
            return Read(file, path, schema, read, what, bounds);
        }
    }

    /// <summary>
    /// Reads the plan <paramref name="file"/> holds, opened from <paramref name="path"/>. A part the plan names by a relative
    /// path is found from the plan's folder; a plan piped in — <c>--plan &lt;(jq …)</c>, <c>--plan /dev/stdin</c> — has none,
    /// and its parts are found from the working directory, as the command line's are.
    /// </summary>
    /// <param name="file">The plan's file, opened.</param>
    /// <param name="path">Its path, which a refusal names.</param>
    /// <param name="schema">The file name of the schema it follows.</param>
    /// <param name="read">What reads the plan out of its JSON.</param>
    /// <param name="what">What it is, as a refusal names it.</param>
    /// <param name="bounds">How long it may be and how deep it may nest; <see cref="MaxLength"/> and eight levels by default.</param>
    /// <exception cref="ToolInputException">The plan cannot be read: unreadable, or longer than its bounds let it be.</exception>
    /// <exception cref="ToolUsageException">The plan is not JSON, holds a string that is no text, or does not follow its schema.</exception>
    public static TPlan Read<TPlan>(Stream file, string path, string schema, Reading<TPlan> read, string what = "plan", PlanBounds? bounds = null)
    {
        var held = bounds ?? Bounds;
        ReadOnlyMemory<byte> bytes;

        try
        {
            bytes = ReadAll(file, path, held.MaxLength, what, held.Remedy);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new ToolInputException($"{path}: {exception.Message}", exception);
        }

        var folder = FolderOf(file, path);

        // A plan is UTF-8; an editor may write a byte order mark before it, which RFC 8259 lets a reader ignore.
        if (bytes.Span.StartsWith("\uFEFF"u8))
        {
            bytes = bytes[3..];
        }

        JsonDocument? json = null;

        try
        {
            json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = held.MaxDepth, AllowDuplicateProperties = false });
            return read(new PlanReader(path, schema), json.RootElement, folder);
        }
        catch (JsonException exception)
        {
            throw new ToolUsageException($"{path}: the {what} is not JSON: {exception.Message}");
        }
        catch (InvalidOperationException exception)
        {
            // A parsed document keeps its escapes: a member's name or a string escaping a lone surrogate, which UTF-16 does
            // not encode, fails when it is read as text — the names by the parse, which compares them, the strings later.
            // Every kind is checked before it is read, so that no other read throws it.
            throw new ToolUsageException($"{path}: the {what} holds a string that is no text: {exception.Message}");
        }
        finally
        {
            json?.Dispose();
        }
    }

    /// <summary>
    /// The folder a relative part is found from: the plan's own, or null — the working directory — for a plan piped in: a
    /// stream that cannot seek, or a descriptor a shell names — <c>/dev/stdin</c>, <c>/dev/fd/N</c>, <c>/proc/…/fd/N</c> —, a
    /// pipe or a file the shell opened, whose folder is not where the plan was written.
    /// </summary>
    public static string? FolderOf(Stream file, string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        return !file.CanSeek || Descriptor(full) ? null : System.IO.Path.GetDirectoryName(full);

        static bool Descriptor(string full)
        {
            if (OperatingSystem.IsWindows())
            {
                return false;
            }

            if (full == "/dev/stdin" || full.StartsWith("/dev/fd/", StringComparison.Ordinal))
            {
                return true;
            }

            // /proc/self/fd/N, /proc/<pid>/fd/N, /proc/<pid>/task/<tid>/fd/N.
            return full.StartsWith("/proc/", StringComparison.Ordinal) && full.Contains("/fd/", StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Reads the whole of <paramref name="file"/>, <paramref name="most"/> bytes at most: a file by its length, checked before a
    /// byte is read; a pipe, which gives none — <c>--plan &lt;(jq …)</c> —, a chunk at a time, refused once it passes the bound.
    /// </summary>
    /// <param name="file">The file, opened.</param>
    /// <param name="path">Its path, which a refusal names.</param>
    /// <param name="most">The most bytes it may hold: <see cref="MaxLength"/> for a plan, <see cref="MergePlan.MaxMetadataLength"/> for a packet, <see cref="OutlineCommand.MaxLength"/> for an outline.</param>
    /// <param name="what">What it is, as a refusal names it: <c>plan</c>, <c>packet</c>, <c>outline</c>.</param>
    /// <exception cref="ToolInputException">The file is longer than <paramref name="most"/>.</exception>
    public static ReadOnlyMemory<byte> ReadAll(Stream file, string path, int most, string what, string remedy = "")
    {
        if (file.CanSeek)
        {
            if (file.Length > most)
            {
                throw new ToolInputException($"{path}: the {what} is {file.Length} bytes long, past the {most} it may take.{remedy}");
            }

            var bytes = new byte[file.Length];
            file.ReadExactly(bytes);
            return bytes;
        }

        var buffer = new byte[4096];
        var count = 0;

        while (true)
        {
            if (count == buffer.Length)
            {
                if (count > most)
                {
                    throw new ToolInputException($"{path}: the {what} is longer than the {most} bytes it may take.{remedy}");
                }

                Array.Resize(ref buffer, Grown(buffer.Length, most));
            }

            var read = file.Read(buffer, count, buffer.Length - count);

            if (read == 0)
            {
                return buffer.AsMemory(0, count);
            }

            count += read;
        }
    }

    /// <summary>The length a buffer of <paramref name="length"/> bytes grows to: twice as long, one byte past <paramref name="most"/> at most.</summary>
    public static int Grown(int length, int most) => (int)Math.Min(length * 2L, most + 1L);
}
