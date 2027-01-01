namespace AdCodicem.Pdf.Html;

/// <summary>A document that is a text: a case of <see cref="HtmlSource"/>.</summary>
public sealed record HtmlText : HtmlSource
{
    internal HtmlText(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        Html = html;
    }

    /// <summary>Gets the document.</summary>
    public string Html { get; }
}
