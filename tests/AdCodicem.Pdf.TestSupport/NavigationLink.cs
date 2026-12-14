namespace AdCodicem.Pdf.TestSupport;

/// <summary>A link annotation as a reader follows it: the page it opens, or the URI it follows.</summary>
/// <param name="Page">The index of the page the link opens; <see langword="null"/> for a URI or a link going nowhere.</param>
/// <param name="Uri">The URI the link follows; <see langword="null"/> for a link within the document.</param>
public readonly record struct NavigationLink(int? Page, string? Uri);
