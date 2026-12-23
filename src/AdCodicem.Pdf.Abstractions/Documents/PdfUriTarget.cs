namespace AdCodicem.Pdf.Documents;

/// <summary>
/// An outline item that follows a URI (ISO 32000-1, 12.6.4.7), made with <see cref="PdfOutlineTarget.ToUri"/>.
/// </summary>
public sealed record PdfUriTarget : PdfOutlineTarget
{
    internal PdfUriTarget(string uri) => Uri = uri;

    /// <summary>Gets the URI, in ASCII: each byte past it a document writes is percent-encoded.</summary>
    public string Uri { get; }
}
