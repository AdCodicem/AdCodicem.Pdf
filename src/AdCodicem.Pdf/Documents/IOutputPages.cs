using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The pages of a document made of parts, in the order the parts give them, as the merges of its catalog see them: each
/// page's number, and where it lands in the document written.
/// </summary>
/// <remarks>
/// A document written whole lists its pages in the parts' order, or in the one <see cref="PdfPageOrder"/> asks for
/// (<see cref="BalancedPageTree"/>). Pages inserted into a
/// document (#1038) are written after the document's own, as a second part, and land among them
/// (<see cref="PageInsertion"/>): a merge that names a page by its place in the document — a label, a report entry — asks
/// <see cref="Position"/>.
/// </remarks>
internal interface IOutputPages
{
    /// <summary>Gets how many pages the document written has.</summary>
    int Count { get; }

    /// <summary>Gives the number of the page the parts give <paramref name="written"/>th, counted from 0.</summary>
    PdfObjectId Page(int written);

    /// <summary>Gives the index in the document written of the page the parts give <paramref name="written"/>th.</summary>
    int Position(int written);

    /// <summary>Gives the number of the page the document written lists at <paramref name="position"/>, counted from 0.</summary>
    PdfObjectId PageAt(int position);
}
