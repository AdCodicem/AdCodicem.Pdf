using System.Globalization;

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

    /// <summary>Gives the stylesheet as text: <c>CSS text of 1200 characters</c>.</summary>
    /// <returns>What the stylesheet is, and its length.</returns>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"CSS text of {Css.Length} characters");
}
