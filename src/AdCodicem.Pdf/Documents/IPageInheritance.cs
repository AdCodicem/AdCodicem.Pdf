using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Gives a page attached again under another node the attributes it inherited through its own <c>/Parent</c> chain —
/// resources, media box, crop box, rotation —, as a save writes it (<see cref="PageReattachment"/>).
/// </summary>
internal interface IPageInheritance
{
    /// <summary>
    /// Writes into <paramref name="written"/> each attribute <paramref name="page"/> lacks and its parents gave it, as the repair
    /// that attached it resolved them: no object is read but the nodes that give one.
    /// </summary>
    void Give(PdfDictionary page, PdfDictionary written);
}
