namespace AdCodicem.Pdf.Html.Css;

/// <summary>How the case of ASCII letters counts in an attribute's value.</summary>
internal enum CssAttributeCase : byte
{
    /// <summary>It counts.</summary>
    Sensitive,

    /// <summary>It does not: the selector ends with <c>i</c>.</summary>
    Insensitive,

    /// <summary>It does not on an element of HTML, whose standard says so of the attribute (4.16.2), and counts on another.</summary>
    InsensitiveInHtml,
}
