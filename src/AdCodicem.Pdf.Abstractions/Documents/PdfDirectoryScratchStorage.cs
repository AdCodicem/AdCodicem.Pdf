namespace AdCodicem.Pdf.Documents;

/// <summary>A file in a directory the caller names, made by <see cref="PdfScratchStorage.In"/>, kept as the temporary one is.</summary>
public sealed record PdfDirectoryScratchStorage : PdfScratchStorage
{
    internal PdfDirectoryScratchStorage(string directory) => Directory = directory;

    /// <summary>Gets the directory.</summary>
    public string Directory { get; }
}
