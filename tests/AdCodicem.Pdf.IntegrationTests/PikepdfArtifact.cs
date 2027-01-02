namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>An artifact of a page, as pikepdf reads its property list (ISO 32000-2, 14.8.2.2.2).</summary>
/// <param name="Type">Its type, such as <c>/Pagination</c>; null where none is said.</param>
/// <param name="Subtype">Its subtype, such as <c>/Header</c>; null where none is said.</param>
/// <param name="Attached">The edges of the page it is attached to.</param>
/// <param name="Forms">The object numbers of the forms drawn in it.</param>
public sealed record PikepdfArtifact(string? Type, string? Subtype, IReadOnlyList<string> Attached, IReadOnlyList<int> Forms);
