using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What one kind of annotation adds to what every annotation is written with (<see cref="AnnotationWriter"/>).</summary>
/// <param name="Subtype">Its <c>/Subtype</c>.</param>
/// <param name="Area">Its <c>/Rect</c>, which holds all its appearance draws.</param>
/// <param name="Appearance">What it looks like.</param>
internal sealed record AnnotationDraft(PdfAnnotationSubtype Subtype, PdfRectangle Area, AnnotationAppearance Appearance)
{
    /// <summary>Gets the entries of its own, such as <c>/QuadPoints</c>.</summary>
    public PdfDictionary Entries { get; init; } = new(0);

    /// <summary>Gets the flags of its own, beside those of where it is seen and of its lock.</summary>
    public PdfAnnotationFlags Flags { get; init; }

    /// <summary>Gets whether its color is written, its <c>/C</c>: an answer, which nothing shows on the page, has none.</summary>
    public bool IsColored { get; init; } = true;

    /// <summary>Gets the window its text is shown in; null for none.</summary>
    public AnnotationWindow? Window { get; init; }

    /// <summary>Gets the version it needs, ten times its value, and what needs it, as a report says it: <c>a highlight annotation</c>.</summary>
    public required (int Version, string Cause) Need { get; init; }

    /// <summary>
    /// Drafts <paramref name="annotation"/>, judging what it draws: the one place that knows every kind written, to which a new one adds its arm.
    /// </summary>
    /// <param name="annotation">The annotation.</param>
    /// <param name="judge">What judges what is drawn by what the document claims.</param>
    public static AnnotationDraft Of(PdfAnnotationSpec annotation, ClaimJudge judge) => annotation switch
    {
        PdfHighlight highlight => TextMarkupDrafts.Of(highlight, judge),
        PdfNote note => NoteDrafts.Of(note, judge),
        PdfCaret caret => NoteDrafts.Of(caret, judge),
    };
}
