namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// A document written from a corpus document whose pages inherit what they show (<see cref="AssemblyRoundTrips.Inheriting"/>):
/// a page extracted alone, the last page moved first, or the first page turned a quarter, saved one way.
/// </summary>
/// <param name="Name">What was done, for a message and a file name.</param>
/// <param name="Written">The bytes written.</param>
/// <param name="SourcePages">The page of the source each page written shows, counted from 0.</param>
/// <param name="Extracted">Whether the document is a page extracted alone, which holds what it inherited as its own entries.</param>
/// <param name="Turned">Whether its first page was turned a quarter clockwise, which changes that page's <c>/Rotate</c> alone.</param>
public sealed record InheritedPageEdit(string Name, byte[] Written, int[] SourcePages, bool Extracted, bool Turned);
