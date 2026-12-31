namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The annotations pikepdf lists in a document, and what it finds left of others.</summary>
/// <param name="Annotations">Each annotation of each page, in order: its page, its subtype and its author.</param>
/// <param name="Dangling">What names an annotation no page lists: an annotation's entry, or an object reference of the structure tree.</param>
/// <param name="Unowned">How many entries of the parent tree no page, form or annotation has the key of.</param>
/// <param name="Problems">How many problems and warnings qpdf has with the document.</param>
public sealed record PikepdfAnnotationTies(IReadOnlyList<(int Page, string? Subtype, string? Author)> Annotations, IReadOnlyList<string> Dangling, int Unowned, int Problems);
