namespace AdCodicem.Pdf.Cli;

/// <summary>
/// Where a verb that writes a file puts it. The library will not replace the file a document reads while it holds it
/// open: an output that is the input is written beside it, under a hidden name, and moved over it by
/// <see cref="Commit"/> once the document is closed. A verb that writes the stream itself has every output written
/// beside, so that a failure halfway leaves no truncated file in its place.
/// </summary>
internal sealed class OutputFile
{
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
        WritePath = beside
            ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!, $".{Path.GetFileName(output)}.{Path.GetRandomFileName()}")
            : output;
    }

    /// <summary>The file the caller named.</summary>
    public string Output { get; }

    /// <summary>Whether the output is written beside its place, then moved into it.</summary>
    public bool InPlace { get; }

    /// <summary>The file the library writes: the output, or a file beside it.</summary>
    public string WritePath { get; }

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

    /// <summary>Whether <paramref name="first"/> and <paramref name="second"/> name the same file, as their full paths say.</summary>
    internal static bool SameFile(string first, string second) => string.Equals(
        Path.GetFullPath(first),
        Path.GetFullPath(second),
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
