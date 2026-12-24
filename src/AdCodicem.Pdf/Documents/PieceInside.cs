using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>A link to a part's file: it leads into the document written.</summary>
/// <param name="File">The name of the file the link opens; null where none is known.</param>
/// <param name="Part">The part, counted from 0.</param>
/// <param name="Destination">Where it leads, as the go-to written in its place names it.</param>
/// <param name="Lost">What the link named that the document written lacks, for a report's message: it leads to the part's first page; null for nothing.</param>
/// <param name="Read">How the page was read where the link does not say it plainly, for a report's message; null where it does.</param>
internal sealed record PieceInside(string? File, int Part, PdfObject Destination, string? Lost, string? Read) : PieceLanding(File)
{
    /// <summary>Gets the named destination it leads to; null where it leads to a page.</summary>
    public PieceLinks.Name? Name { get; init; }
}
