namespace AdCodicem.Pdf.Documents;

/// <summary>A file read where it lies: a case of <see cref="PdfAssemblyPartSource"/> and of <see cref="PdfImageSource"/>.</summary>
public sealed record PdfFilePath
{
    /// <summary>Names the file at <paramref name="path"/>, which is opened when it is read.</summary>
    /// <param name="path">The file.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public PdfFilePath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Path = path;
    }

    /// <summary>Gets the file's path, as it was given.</summary>
    public string Path { get; }
}
