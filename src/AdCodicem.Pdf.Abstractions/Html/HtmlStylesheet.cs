namespace AdCodicem.Pdf.Html;

/// <summary>A stylesheet an application adds to the documents it renders: a text (<see cref="HtmlStylesheetText"/>) or a file (<see cref="HtmlStylesheetFile"/>).</summary>
public closed record HtmlStylesheet
{
    /// <summary>Gives a stylesheet that is a text.</summary>
    /// <param name="css">The rules.</param>
    /// <returns>The stylesheet.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="css"/> is null.</exception>
    public static HtmlStylesheetText FromText(string css) => new(css);

    /// <summary>Gives a stylesheet that is a file, which the application allows by naming it. It allows nothing else: what the file imports comes from <see cref="PdfRenderOptions.Resources"/>.</summary>
    /// <param name="path">The file, read at each render, which fails where it cannot be.</param>
    /// <returns>The stylesheet.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty, or has the character U+0000.</exception>
    public static HtmlStylesheetFile FromFile(string path) => new(path);
}
