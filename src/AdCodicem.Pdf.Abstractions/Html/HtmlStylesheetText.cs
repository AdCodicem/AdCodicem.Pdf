namespace AdCodicem.Pdf.Html;

/// <summary>A stylesheet that is a text: a case of <see cref="HtmlStylesheet"/>.</summary>
public sealed record HtmlStylesheetText : HtmlStylesheet
{
    internal HtmlStylesheetText(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        Css = css;
    }

    /// <summary>Gets the rules.</summary>
    public string Css { get; }
}
