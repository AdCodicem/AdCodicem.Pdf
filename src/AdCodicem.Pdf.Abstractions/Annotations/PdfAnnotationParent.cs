using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// The annotation another answers or is grouped with, its <c>/IRT</c>: named, not followed, since a file may tie annotations in a circle.
/// </summary>
/// <param name="Id">The object the parent is, which <see cref="PdfAnnotation.Id"/> of an annotation of the same page gives in a file that is right.</param>
/// <param name="Relation">How the two are tied.</param>
public sealed record PdfAnnotationParent(PdfObjectId Id, PdfAnnotationRelation Relation);
