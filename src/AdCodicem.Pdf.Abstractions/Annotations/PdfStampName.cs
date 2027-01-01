using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What a stamp annotation says it is, its <c>/Name</c> (ISO 32000-2, 12.5.6.12, table 184): the name, without its slash.</summary>
/// <remarks>
/// The named values are those the standard lists. A file may write another name, which reads as itself: Acrobat gives each of its own stamps one. One longer than 127
/// bytes, the longest ISO 32000-1 has a reader take, reads as <see cref="Draft"/>.
/// </remarks>
[ValueObject<string>(MaxLength = 127, ExplicitConversionFromValue = true, Description = "What a stamp annotation says it is, such as Approved.")]
public readonly partial struct PdfStampName : IValueObjectValidator<string>
{
    /// <summary>The document is approved.</summary>
    [KnownValue]
    public static readonly PdfStampName Approved = Known("Approved");

    /// <summary>It is an experiment.</summary>
    [KnownValue]
    public static readonly PdfStampName Experimental = Known("Experimental");

    /// <summary>It is not approved.</summary>
    [KnownValue]
    public static readonly PdfStampName NotApproved = Known("NotApproved");

    /// <summary>It is given as it is.</summary>
    [KnownValue]
    public static readonly PdfStampName AsIs = Known("AsIs");

    /// <summary>It is out of date.</summary>
    [KnownValue]
    public static readonly PdfStampName Expired = Known("Expired");

    /// <summary>It is not to be published.</summary>
    [KnownValue]
    public static readonly PdfStampName NotForPublicRelease = Known("NotForPublicRelease");

    /// <summary>It is confidential.</summary>
    [KnownValue]
    public static readonly PdfStampName Confidential = Known("Confidential");

    /// <summary>It is final.</summary>
    [KnownValue]
    public static readonly PdfStampName Final = Known("Final");

    /// <summary>What it is about is sold.</summary>
    [KnownValue]
    public static readonly PdfStampName Sold = Known("Sold");

    /// <summary>It is a department's own.</summary>
    [KnownValue]
    public static readonly PdfStampName Departmental = Known("Departmental");

    /// <summary>Comments are asked for.</summary>
    [KnownValue]
    public static readonly PdfStampName ForComment = Known("ForComment");

    /// <summary>It is top secret.</summary>
    [KnownValue]
    public static readonly PdfStampName TopSecret = Known("TopSecret");

    /// <summary>It is a draft, the default.</summary>
    [KnownValue]
    public static readonly PdfStampName Draft = Known("Draft");

    /// <summary>It may be published.</summary>
    [KnownValue]
    public static readonly PdfStampName ForPublicRelease = Known("ForPublicRelease");

    /// <summary>Accepts a name of one character at least, each from U+0001 to U+00FF: a byte of the name, never the null one.</summary>
    /// <param name="value">The name, without its slash.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => PdfNameRule.Validate(value, "A stamp's name");
}
