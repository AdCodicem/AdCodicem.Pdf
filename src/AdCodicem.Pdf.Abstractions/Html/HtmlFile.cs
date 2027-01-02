namespace AdCodicem.Pdf.Html;

/// <summary>A document that is a file, in the encoding it says, found as browsers do, and in UTF-8 where it says none: a case of <see cref="HtmlSource"/>.</summary>
public sealed record HtmlFile : HtmlSource
{
    internal HtmlFile(string path)
    {
        Path = HtmlPath.Checked(path);
    }

    /// <summary>Gets the file's path, as it was given.</summary>
    public string Path { get; }
}
