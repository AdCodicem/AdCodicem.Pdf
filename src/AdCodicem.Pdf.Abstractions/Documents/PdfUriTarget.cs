namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The following of a URI (ISO 32000-1, 12.6.4.7), made with <see cref="PdfLinkTarget.ToUri"/>.
/// </summary>
public sealed record PdfUriTarget : PdfLinkTarget
{
    internal PdfUriTarget(string uri) => Uri = uri;

    /// <summary>Gets the URI, in ASCII: each byte past it a document writes is percent-encoded.</summary>
    public string Uri { get; }
}
