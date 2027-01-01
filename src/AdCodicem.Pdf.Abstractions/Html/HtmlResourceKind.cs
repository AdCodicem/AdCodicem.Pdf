namespace AdCodicem.Pdf.Html;

/// <summary>What a document asks a resource for.</summary>
/// <remarks>Later milestones add kinds: a resolver that switches on it keeps a default arm.</remarks>
public enum HtmlResourceKind
{
    /// <summary>A stylesheet: of <c>link</c>, or of <c>@import</c>.</summary>
    Stylesheet,

    /// <summary>An image: of <c>img</c>, or of a <c>url()</c> that is drawn.</summary>
    Image,

    /// <summary>A font: of <c>@font-face</c>.</summary>
    Font,

    /// <summary>A file attached to the PDF.</summary>
    Attachment,
}
