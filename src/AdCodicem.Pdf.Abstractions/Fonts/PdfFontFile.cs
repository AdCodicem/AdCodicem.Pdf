namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// A font file, every face of a collection, read where it lies when the registry is built and as its glyphs are needed: a case of
/// <see cref="PdfFontSource"/>. It must not change while the registry is in use.
/// </summary>
public sealed record PdfFontFile : PdfFontSource
{
    /// <summary>Names the font file at <paramref name="path"/>.</summary>
    /// <param name="path">The file.</param>
    /// <param name="options">What the font is taken for; what it says of itself when null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public PdfFontFile(string path, PdfFontOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        (Path, Options) = (path, options ?? PdfFontOptions.Default);
    }

    /// <summary>Gets the file's path, as it was given.</summary>
    public string Path { get; }

    /// <summary>Gets what the font is taken for.</summary>
    public PdfFontOptions Options { get; }
}
