namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// What a free text is to a viewer, its <c>/IT</c>: a text in a box (<see cref="PdfPlainFreeText"/>), one with a line to what it is about
/// (<see cref="PdfCalloutFreeText"/>), or one typed on the page (<see cref="PdfTypewrittenFreeText"/>). Immutable, and safe to share.
/// </summary>
public closed record PdfFreeTextKind
{
    private protected PdfFreeTextKind()
    {
    }

    /// <summary>Gets a text in a box, which is the default.</summary>
    public static PdfFreeTextKind Plain { get; } = new PdfPlainFreeText();

    /// <summary>Gets a text typed on the page.</summary>
    public static PdfFreeTextKind Typewritten { get; } = new PdfTypewrittenFreeText();
}
