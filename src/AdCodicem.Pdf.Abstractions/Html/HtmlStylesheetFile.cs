namespace AdCodicem.Pdf.Html;

/// <summary>A stylesheet that is a file: a case of <see cref="HtmlStylesheet"/>.</summary>
public sealed record HtmlStylesheetFile : HtmlStylesheet
{
    internal HtmlStylesheetFile(string path)
    {
        Path = HtmlPath.Checked(path);
    }

    /// <summary>Gets the file's path, as it was given.</summary>
    public string Path { get; }
}
