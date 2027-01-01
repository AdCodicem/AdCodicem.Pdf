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

    /// <summary>Gets what stands for it where it is read aloud, written as its <c>/Contents</c> in a tagged document where the caller says nothing.</summary>
    public string Description { get; init; } = Subtype.Value;

    /// <summary>Gets the window its text is shown in; null for none.</summary>
    public AnnotationWindow? Window { get; init; }

    /// <summary>Gets what putting it reports.</summary>
    public IReadOnlyList<PdfOperationEntry> Reports { get; init; } = [];

    /// <summary>Gets the version it needs, ten times its value, and what needs it, as a report says it: <c>a highlight annotation</c>.</summary>
    public required (int Version, string Cause) Need { get; init; }

    /// <summary>
    /// Drafts <paramref name="annotation"/>, judging what it draws: the one place that knows every kind written, to which a new one adds its arm.
    /// </summary>
    /// <param name="annotation">The annotation.</param>
    /// <param name="judge">What judges what is drawn by what the document claims.</param>
    /// <param name="document">The document, which a link leads to places of.</param>
    /// <param name="page">The page it goes on.</param>
    /// <param name="fonts">The fonts its texts are drawn with, read only where there is one.</param>
    /// <param name="rotation">How far it is shown turned, its page's rotation unless it is kept upright: what stands upright is drawn turned back by it.</param>
    public static AnnotationDraft Of(PdfAnnotationSpec annotation, ClaimJudge judge, PdfDocument document, PdfPage page, Lazy<PdfFontRegistry> fonts, PdfPageRotation rotation) => annotation switch
    {
        PdfHighlight highlight => TextMarkupDrafts.Of(highlight, judge),
        PdfLink link => LinkDrafts.Of(link, judge, document),
        PdfShape shape => ShapeDrafts.Of(shape, judge, new AnnotationFonts(fonts), rotation),
        PdfFreeText text => FreeTextDrafts.Of(text, document, page, fonts.Value, judge, rotation),
        PdfNote note => NoteDrafts.Of(note, judge),
        PdfCaret caret => NoteDrafts.Of(caret, judge, rotation),
        PdfUnderline underline => TextMarkupDrafts.Of(underline, judge),
        PdfStrikeOut strikeOut => TextMarkupDrafts.Of(strikeOut, judge),
        PdfSquiggly squiggly => TextMarkupDrafts.Of(squiggly, judge),
    };
}
