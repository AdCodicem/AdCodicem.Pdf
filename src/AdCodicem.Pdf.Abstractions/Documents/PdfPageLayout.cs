using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// How a document asks a viewer to lay its pages out when it opens (<c>/PageLayout</c>, ISO 32000-1, 7.7.2); a name, such as
/// <c>OneColumn</c>.
/// </summary>
/// <remarks>
/// The layouts ISO 32000 defines are the named values below. Another name, which a file may write, is a layout all the same,
/// read and written as it is: a viewer that does not know it lays the pages out as <see cref="SinglePage"/> asks. The value
/// is the name's bytes, each a character, as <see cref="Objects.PdfName.Value"/> holds them.
/// </remarks>
[ValueObject<string>(MinLength = 1, MaxLength = PdfNameValue.MaxLength, Description = "A page layout: the name of how a document lays its pages out, such as OneColumn.")]
public readonly partial struct PdfPageLayout : IValueObjectValidator<string>
{
    /// <summary>One page at a time: the default.</summary>
    [KnownValue]
    public static readonly PdfPageLayout SinglePage = Known("SinglePage");

    /// <summary>The pages in one column.</summary>
    [KnownValue]
    public static readonly PdfPageLayout OneColumn = Known("OneColumn");

    /// <summary>The pages in two columns, the odd-numbered ones on the left.</summary>
    [KnownValue]
    public static readonly PdfPageLayout TwoColumnLeft = Known("TwoColumnLeft");

    /// <summary>The pages in two columns, the odd-numbered ones on the right.</summary>
    [KnownValue]
    public static readonly PdfPageLayout TwoColumnRight = Known("TwoColumnRight");

    /// <summary>Two pages at a time, the odd-numbered one on the left (PDF 1.5).</summary>
    [KnownValue]
    public static readonly PdfPageLayout TwoPageLeft = Known("TwoPageLeft");

    /// <summary>Two pages at a time, the odd-numbered one on the right (PDF 1.5).</summary>
    [KnownValue]
    public static readonly PdfPageLayout TwoPageRight = Known("TwoPageRight");

    /// <summary>Accepts a name's bytes, each a character other than U+0000 and up to U+00FF.</summary>
    /// <param name="value">The name, without its solidus.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => PdfNameValue.Validate(value);
}
