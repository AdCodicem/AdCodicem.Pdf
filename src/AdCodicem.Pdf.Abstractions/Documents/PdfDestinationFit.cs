using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// How a destination shows its page (ISO 32000-1, 12.3.2.2, Table 151): the name an explicit destination writes after its
/// page, such as <c>FitH</c>, which says which of <see cref="PdfDestination"/>'s numbers it takes.
/// </summary>
/// <remarks>
/// The fits ISO 32000 defines are the named values below. Another name, which a file may write, is a fit all the same, read
/// and written as it is, with no number: a viewer that does not know it opens the page as it was shown. The value is the
/// name's bytes, each a character, as <see cref="Objects.PdfName.Value"/> holds them.
/// </remarks>
[ValueObject<string>(MinLength = 1, MaxLength = PdfNameValue.MaxLength, Description = "A destination's fit: the name of how it shows its page, such as FitH.")]
public readonly partial struct PdfDestinationFit : IValueObjectValidator<string>
{
    /// <summary>
    /// The point <see cref="PdfDestination.Left"/>, <see cref="PdfDestination.Top"/> at the window's top left corner, magnified
    /// by <see cref="PdfDestination.Zoom"/>; a number left out keeps the viewer's.
    /// </summary>
    [KnownValue]
    public static readonly PdfDestinationFit XYZ = Known("XYZ");

    /// <summary>The whole page in the window.</summary>
    [KnownValue]
    public static readonly PdfDestinationFit Fit = Known("Fit");

    /// <summary>The page's width in the window, <see cref="PdfDestination.Top"/> at its top edge.</summary>
    [KnownValue]
    public static readonly PdfDestinationFit FitH = Known("FitH");

    /// <summary>The page's height in the window, <see cref="PdfDestination.Left"/> at its left edge.</summary>
    [KnownValue]
    public static readonly PdfDestinationFit FitV = Known("FitV");

    /// <summary>
    /// The rectangle <see cref="PdfDestination.Left"/>, <see cref="PdfDestination.Bottom"/>, <see cref="PdfDestination.Right"/>,
    /// <see cref="PdfDestination.Top"/> in the window: the one fit that needs its four numbers.
    /// </summary>
    [KnownValue]
    public static readonly PdfDestinationFit FitR = Known("FitR");

    /// <summary>The page's bounding box, what its content covers, in the window (PDF 1.1).</summary>
    [KnownValue]
    public static readonly PdfDestinationFit FitB = Known("FitB");

    /// <summary>The bounding box's width in the window, <see cref="PdfDestination.Top"/> at its top edge (PDF 1.1).</summary>
    [KnownValue]
    public static readonly PdfDestinationFit FitBH = Known("FitBH");

    /// <summary>The bounding box's height in the window, <see cref="PdfDestination.Left"/> at its left edge (PDF 1.1).</summary>
    [KnownValue]
    public static readonly PdfDestinationFit FitBV = Known("FitBV");

    /// <summary>Accepts a name's bytes, each a character other than U+0000 and up to U+00FF.</summary>
    /// <param name="value">The name, without its solidus.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => PdfNameValue.Validate(value);
}
