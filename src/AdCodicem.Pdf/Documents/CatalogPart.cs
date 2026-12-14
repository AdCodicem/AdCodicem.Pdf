namespace AdCodicem.Pdf.Documents;

/// <summary>
/// One part of a document made of parts once its pages are copied, its copier still open: what a merge of its catalog
/// carries goes through <see cref="Copier"/> (<see cref="PdfObjectCopier.Carry"/>).
/// </summary>
/// <param name="Source">The part.</param>
/// <param name="Copier">The copier of the part's objects, whose page map holds the part's pages.</param>
/// <param name="Buffer">The copy buffer.</param>
internal readonly record struct CatalogPart(CatalogSource Source, PdfObjectCopier Copier, byte[] Buffer);
