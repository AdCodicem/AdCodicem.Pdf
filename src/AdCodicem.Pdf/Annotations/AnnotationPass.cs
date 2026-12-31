using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Reads the annotations of the pages of a document one after the other: a long value they share is read once for all of them, and an annotation that
/// several pages list is weighed each time but the first.
/// </summary>
/// <param name="document">The document.</param>
/// <param name="weighed">What is read again is weighed there.</param>
internal sealed class AnnotationPass(PdfDocument document, MarksInFile weighed)
{
    private readonly AnnotationValues _values = new(document, AnnotationUse.Edited);
    private readonly HashSet<PdfObjectId> _met = [];

    /// <summary>Reads the annotation at <paramref name="position"/> of a page; null for what is none.</summary>
    /// <exception cref="PdfLimitExceededException">Pages list the same annotations, for more than may be read again.</exception>
    public PdfAnnotation? Read(PdfPageIndex page, PdfObjectId? holder, PdfObject entry, int position)
    {
        if (entry is PdfReference reference && reference.AsDictionary() is { } again && !_met.Add(reference.Target()))
        {
            weighed.Weigh(PageResources.WeightOf(again), "The annotations the document's pages share, each read again for each page, are more than may be read.");
        }

        return document.Annotations.Read(page, holder, entry, position, _values);
    }
}
