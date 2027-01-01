using System.Globalization;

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

    /// <summary>Gives the source as text: <c>HTML text of 1200 characters</c>, and nothing of what it holds.</summary>
    /// <returns>What the source is, and its length.</returns>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"HTML text of {Html.Length} characters");
}
