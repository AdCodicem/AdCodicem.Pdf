using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Where an annotation read earlier is now, after the edits made since (<see cref="PdfAnnotationCollection.Locate"/>).</summary>
/// <param name="Page">The page, as the document now has it.</param>
/// <param name="Position">Its place in the page's <c>/Annots</c>, from 0.</param>
/// <param name="Id">The object it is; null for one written in the page.</param>
internal sealed record AnnotationPlace(PdfPage Page, int Position, PdfObjectId? Id);
