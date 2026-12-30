using System.Globalization;
using System.Text.Unicode;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>What a mark is known by in a document, so that it can be found, replaced and removed later, from another process too.</summary>
/// <remarks>
/// Written <c>(PdfMarkId)"draft"</c>. It is not blank and holds no control character and no lone surrogate, which no text of a file writes; the white
/// space around it is no part of it, and its case counts. The named values are the ones each kind of mark has unless it is given another.
/// </remarks>
[ValueObject<string>(ExplicitConversionFromValue = true, Description = "What a mark is known by in a document, such as stamp.")]
public readonly partial struct PdfMarkId : IValueObjectNormalizer<string>, IValueObjectValidator<string>
{
    /// <summary>A stamp's or a watermark's, unless it is given another.</summary>
    [KnownValue]
    public static readonly PdfMarkId Stamp = Known("stamp");

    /// <summary>A header's and footer's, unless it is given another.</summary>
    [KnownValue]
    public static readonly PdfMarkId HeaderFooter = Known("header-footer");

    /// <summary>An exhibit stamp's, unless it is given another.</summary>
    [KnownValue]
    public static readonly PdfMarkId Exhibit = Known("exhibit");

    /// <summary>A Bates numbering's, unless it is given another.</summary>
    [KnownValue]
    public static readonly PdfMarkId Bates = Known("bates");

    /// <summary>Leaves out the white space around the identifier.</summary>
    /// <param name="value">The identifier as written.</param>
    /// <returns>The identifier.</returns>
    public static string NormalizeValue(string value) => value.Trim();

    /// <summary>Accepts an identifier that holds no control character and no lone surrogate.</summary>
    /// <param name="value">The identifier, once normalized.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value)
    {
        foreach (var character in value)
        {
            if (char.GetUnicodeCategory(character) == UnicodeCategory.Control)
            {
                return ValidationResult.InvalidFormat("A mark's identifier holds no control character.");
            }
        }

        // A file writes the text of one as another character, by which the mark would never be found again.
        return Utf16.IsValid(value)
            ? ValidationResult.Success
            : ValidationResult.InvalidFormat("A mark's identifier holds no lone surrogate, which UTF-16 does not encode.");
    }
}
