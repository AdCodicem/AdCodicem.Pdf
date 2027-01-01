using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Annotations;

/// <summary>An annotation someone made about a page, as the file has it: it has an author, and can be answered.</summary>
public closed record PdfMarkupAnnotation : PdfAnnotation
{
    private protected PdfMarkupAnnotation()
    {
    }

    /// <summary>Gets who made the annotation, its <c>/T</c>; null where the file does not say.</summary>
    public string? Author { get; internal init; }

    /// <summary>Gets what the annotation is about, its <c>/Subj</c>; null where the file does not say.</summary>
    public string? Subject { get; internal init; }

    /// <summary>Gets when the annotation was made, its <c>/CreationDate</c>; null for no date, or for one that does not read.</summary>
    public DateTimeOffset? Created { get; internal init; }

    /// <summary>Gets how much the annotation hides of what is behind it, its <c>/CA</c>, brought within 0 and 1; opaque where the file does not say.</summary>
    public PdfOpacity Opacity { get; internal init; } = PdfOpacity.Opaque;

    /// <summary>
    /// Gets the text of the annotation's <c>/RC</c>, which is what it says with its looks, less the looks: a line for each paragraph. Null for none, or for
    /// one that is not well-formed XML, or that declares a document type, which is never read: the document's diagnostics say it
    /// (<see cref="Diagnostics.PdfDiagnosticCode.AnnotationEntryIgnored"/>). Null too for one that takes more memory to read than
    /// <see cref="Documents.PdfReaderLimits.MaxContentCheckLength"/> lets it, which the guard reports.
    /// </summary>
    public string? RichText { get; internal init; }

    /// <summary>Gets the annotation this one answers or is grouped with; null for none.</summary>
    public PdfAnnotationParent? Parent { get; internal init; }

    /// <summary>
    /// Gets what this annotation, an answer that is only that, says of its <see cref="Parent"/>: that it is accepted, for one; null for an annotation that
    /// is no such answer, and for one that names a model (<c>/StateModel</c>) and leaves its state out.
    /// </summary>
    public PdfReviewState? State { get; internal init; }
}
