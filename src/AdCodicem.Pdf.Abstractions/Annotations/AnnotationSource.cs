using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Where an annotation was read: the collection that gave it, its page's object, and its place in that page's <c>/Annots</c>.</summary>
/// <param name="Collection">The collection.</param>
/// <param name="Holder">The page's object; null for a page that is no object of its own.</param>
/// <param name="Position">The place in the array, from 0.</param>
internal sealed record AnnotationSource(IPdfAnnotationCollection Collection, PdfObjectId? Holder, int Position);
