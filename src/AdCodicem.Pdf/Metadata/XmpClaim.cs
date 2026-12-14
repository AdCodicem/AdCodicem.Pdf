namespace AdCodicem.Pdf.Metadata;

/// <summary>A property of the PDF/A or the PDF/UA identification schema, as a packet holds it (<see cref="XmpPacket.Claims"/>).</summary>
/// <param name="Namespace">The schema's namespace: <see cref="XmpPropertyInfo.PdfAIdentification"/> or
/// <see cref="XmpPropertyInfo.PdfUAIdentification"/>.</param>
/// <param name="Name">The property's local name: <c>part</c>, <c>conformance</c>, <c>amd</c>, <c>rev</c>.</param>
/// <param name="Value">Its text, or null where it holds markup.</param>
/// <param name="Span">Where it stands, which an edit removes.</param>
internal readonly record struct XmpClaim(string Namespace, string Name, string? Value, XmpSpan Span);
