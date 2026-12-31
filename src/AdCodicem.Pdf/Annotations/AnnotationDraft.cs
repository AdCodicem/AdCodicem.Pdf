using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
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

    /// <summary>Gets what putting it reports.</summary>
    public IReadOnlyList<PdfOperationEntry> Reports { get; init; } = [];

    /// <summary>Gets the version it needs, ten times its value, and what needs it, as a report says it: <c>a highlight annotation</c>.</summary>
    public required (int Version, string Cause) Need { get; init; }

    /// <summary>
    /// Drafts <paramref name="annotation"/>, judging what it draws: the one place that knows every kind written, to which a new one adds its arm.
    /// </summary>
    /// <param name="annotation">The annotation.</param>
    /// <param name="document">The document.</param>
    /// <param name="page">The page it is put on.</param>
    /// <param name="fonts">The fonts its text is drawn with.</param>
    /// <param name="judge">What judges what is drawn by what the document claims.</param>
    public static AnnotationDraft Of(PdfAnnotationSpec annotation, PdfDocument document, PdfPage page, Lazy<PdfFontRegistry> fonts, ClaimJudge judge) => annotation switch
    {
        PdfHighlight highlight => TextMarkupDrafts.Of(highlight, judge),
        PdfFreeText text => FreeTextDrafts.Of(text, document, page, fonts.Value, judge),
    };
}
