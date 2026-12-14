using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// How a document asks a viewer to open it (<c>/PageMode</c>, ISO 32000-1, 7.7.2): the panel shown beside its pages, or
/// full screen; a name, such as <c>UseOutlines</c>.
/// </summary>
/// <remarks>
/// The modes ISO 32000 defines are the named values below. Another name, which a file may write, is a mode all the same,
/// read and written as it is: a viewer that does not know it opens as <see cref="UseNone"/> asks. The value is the name's
/// bytes, each a character, as <see cref="Objects.PdfName.Value"/> holds them.
/// </remarks>
[ValueObject<string>(MinLength = 1, MaxLength = PdfNameValue.MaxLength, Description = "A page mode: the name of how a document opens, such as UseOutlines.")]
public readonly partial struct PdfPageMode : IValueObjectValidator<string>
{
    /// <summary>Neither the outline nor the thumbnails shown: the default.</summary>
    [KnownValue]
    public static readonly PdfPageMode UseNone = Known("UseNone");

    /// <summary>The document's outline — its bookmarks — shown.</summary>
    [KnownValue]
    public static readonly PdfPageMode UseOutlines = Known("UseOutlines");

    /// <summary>The pages' thumbnails shown.</summary>
    [KnownValue]
    public static readonly PdfPageMode UseThumbs = Known("UseThumbs");

    /// <summary>Full screen, no menu bar, window controls nor any other window shown.</summary>
    [KnownValue]
    public static readonly PdfPageMode FullScreen = Known("FullScreen");

    /// <summary>The optional content's panel shown (PDF 1.5).</summary>
    [KnownValue]
    public static readonly PdfPageMode UseOC = Known("UseOC");

    /// <summary>The attachments' panel shown (PDF 1.6).</summary>
    [KnownValue]
    public static readonly PdfPageMode UseAttachments = Known("UseAttachments");

    /// <summary>Accepts a name's bytes, each a character other than U+0000 and up to U+00FF.</summary>
    /// <param name="value">The name, without its solidus.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => PdfNameValue.Validate(value);
}
