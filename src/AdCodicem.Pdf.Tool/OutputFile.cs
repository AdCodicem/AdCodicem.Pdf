namespace AdCodicem.Pdf.Cli;

/// <summary>
/// Where a verb that writes a file puts it. The library will not replace the file a document reads while it holds it
/// open: an output that is the input is written beside it, under a hidden name, and moved over it by
/// <see cref="Commit"/> once the document is closed.
/// </summary>
internal sealed class OutputFile
{
    /// <summary>Places <paramref name="output"/>, the file a verb writes from <paramref name="input"/>.</summary>
    public OutputFile(string input, string output)
    {
        Output = output;
        InPlace = SameFile(input, output);
        WritePath = InPlace
            ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!, $".{Path.GetFileName(output)}.{Path.GetRandomFileName()}")
            : output;
    }

    /// <summary>The file the caller named.</summary>
    public string Output { get; }

    /// <summary>Whether the output is the input.</summary>
    public bool InPlace { get; }

    /// <summary>The file the library writes: the output, or a file beside it when the output is the input.</summary>
    public string WritePath { get; }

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
