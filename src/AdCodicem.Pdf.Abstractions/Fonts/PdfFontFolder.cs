namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// Every font file of a folder and of those within it, in the ordinal order of their paths: a case of <see cref="PdfFontSource"/>.
/// </summary>
/// <remarks>
/// A font file is one named <c>.ttf</c>, <c>.otf</c>, <c>.ttc</c>, <c>.otc</c>, <c>.woff</c> or <c>.woff2</c>. One that holds no font the
/// library draws, or cannot be read, is left out and reported; a folder reached through a link is not entered.
/// </remarks>
public sealed record PdfFontFolder : PdfFontSource
{
    /// <summary>Names the folder at <paramref name="path"/>.</summary>
    /// <param name="path">The folder.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public PdfFontFolder(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Path = path;
    }

    /// <summary>Gets the folder's path, as it was given.</summary>
    public string Path { get; }
}
