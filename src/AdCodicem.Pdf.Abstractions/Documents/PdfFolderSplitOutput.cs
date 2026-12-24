namespace AdCodicem.Pdf.Documents;

/// <summary>The output that writes each part as a file of a folder (<see cref="PdfSplitOutput.ToFolder"/>).</summary>
/// <remarks>
/// A part is written under a temporary name in the folder, and takes its own once it is whole: a write that fails, or is
/// canceled, leaves the parts already written, and no part cut short.
/// </remarks>
public sealed record PdfFolderSplitOutput : PdfSplitOutput
{
    internal PdfFolderSplitOutput(string path, bool overwrite)
    {
        Path = path;
        Overwrite = overwrite;
    }

    /// <summary>Gets the folder's path.</summary>
    public string Path { get; }

    /// <summary>Gets a value indicating whether a file already there under a part's name is replaced.</summary>
    public bool Overwrite { get; }
}
