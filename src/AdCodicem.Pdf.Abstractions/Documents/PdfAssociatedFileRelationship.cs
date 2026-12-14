using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// How an associated file relates to what it is associated with — the document, a page, an annotation —, the
/// <c>/AFRelationship</c> of its file specification (ISO 32000-2, 14.13.2; ISO 19005-3, 6.8): the name, without its slash.
/// </summary>
/// <remarks>
/// The named values are those ISO 32000-2 defines. A file may write another name, which PDF 2.0 allows as a second-class
/// name; it reads as itself. Factur-X and ZUGFeRD invoices relate their XML as <see cref="Alternative"/>, or
/// <see cref="Data"/> or <see cref="Source"/> by profile.
/// </remarks>
[ValueObject<string>(MaxLength = 127, Description = "How an associated file relates to what it is associated with, such as Source or Alternative.")]
public readonly partial struct PdfAssociatedFileRelationship : IValueObjectValidator<string>
{
    /// <summary>The original content the associated item was made from: the spreadsheet a chart was drawn from.</summary>
    [KnownValue]
    public static readonly PdfAssociatedFileRelationship Source = Known("Source");

    /// <summary>The data the associated item shows: the values of a table, a chart's figures.</summary>
    [KnownValue]
    public static readonly PdfAssociatedFileRelationship Data = Known("Data");

    /// <summary>Another representation of the associated item's content: an invoice's XML beside its pages.</summary>
    [KnownValue]
    public static readonly PdfAssociatedFileRelationship Alternative = Known("Alternative");

    /// <summary>A supplement to the associated item's content, to be read with it.</summary>
    [KnownValue]
    public static readonly PdfAssociatedFileRelationship Supplement = Known("Supplement");

    /// <summary>An encrypted payload document (ISO 32000-2, 7.6.7), which the document wraps.</summary>
    [KnownValue]
    public static readonly PdfAssociatedFileRelationship EncryptedPayload = Known("EncryptedPayload");

    /// <summary>The data of the interactive form, as a form submission would give it.</summary>
    [KnownValue]
    public static readonly PdfAssociatedFileRelationship FormData = Known("FormData");

    /// <summary>
    /// A schema that describes the associated item's structure, such as an XML schema: the name <c>Schema</c>, which the
    /// value object's own <c>Schema</c> metadata keeps from naming this field.
    /// </summary>
    [KnownValue]
    public static readonly PdfAssociatedFileRelationship SchemaFile = Known("Schema");

    /// <summary>A relationship not known, or none of the others: the value a file specification without the key means.</summary>
    [KnownValue]
    public static readonly PdfAssociatedFileRelationship Unspecified = Known("Unspecified");

    /// <summary>Accepts a name of one character at least, without a null character, which a PDF name cannot hold.</summary>
    /// <param name="value">The name, without its slash.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) =>
        value.Length > 0 && !value.Contains('\0', StringComparison.Ordinal)
            ? ValidationResult.Success
            : ValidationResult.InvalidFormat("A relationship is a name of one character at least, without a null character.");
}
