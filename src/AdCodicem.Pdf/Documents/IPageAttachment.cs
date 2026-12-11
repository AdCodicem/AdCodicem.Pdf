using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a page attached again under another node is given as a save writes it (<see cref="PageReattachment"/>): the
/// attributes it inherited through its own <c>/Parent</c> chain — resources, media box, crop box, rotation —, and its array
/// of content streams without the references to nothing it held.
/// </summary>
internal interface IPageAttachment
{
    /// <summary>
    /// Writes into <paramref name="written"/> each attribute <paramref name="page"/> lacks and its parents gave it, as the repair
    /// that attached it resolved them: no object is read but the nodes that give one.
    /// </summary>
    void Give(PdfDictionary page, PdfDictionary written);

    /// <summary>
    /// Gives <paramref name="contents"/>, the array of content streams a page attached holds itself, with each reference that
    /// names nothing the document can read left out: a new array, which the page is written with in place of its own.
    /// </summary>
    PdfArray LeaveOut(PdfArray contents);

    /// <summary>
    /// Gives the value the object of number <paramref name="number"/> stands for, when it is one the repair reserved for an
    /// inherited value that weighs, which the save reads from the node that gives it; null for any other number.
    /// </summary>
    PdfObject? Shared(int number);
}
