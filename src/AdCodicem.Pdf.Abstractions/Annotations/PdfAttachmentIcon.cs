using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Annotations;

/// <summary>The icon a file pinned on a page is shown as, its <c>/Name</c> (ISO 32000-2, 12.5.6.15, table 187): the name, without its slash.</summary>
/// <remarks>
/// The named values are those viewers use. The two a table of ISO 32000-1 prints otherwise, <c>GraphPushPin</c> and <c>PaperclipTag</c>, read as the icons
/// they are: a push pin and a paper clip. A file may write another name, which reads as itself. One longer than 127 bytes, the longest
/// ISO 32000-1 has a reader take, reads as <see cref="PushPin"/>.
/// </remarks>
[ValueObject<string>(MaxLength = 127, ExplicitConversionFromValue = true, Description = "The icon a file pinned on a page is shown as, such as Paperclip.")]
public readonly partial struct PdfAttachmentIcon : IValueObjectNormalizer<string>, IValueObjectValidator<string>
{
    /// <summary>A push pin, the default.</summary>
    [KnownValue]
    public static readonly PdfAttachmentIcon PushPin = Known("PushPin");

    /// <summary>A paper clip.</summary>
    [KnownValue]
    public static readonly PdfAttachmentIcon Paperclip = Known("Paperclip");

    /// <summary>A chart.</summary>
    [KnownValue]
    public static readonly PdfAttachmentIcon Graph = Known("Graph");

    /// <summary>A label.</summary>
    [KnownValue]
    public static readonly PdfAttachmentIcon Tag = Known("Tag");

    /// <summary>Gives the icon a table of ISO 32000-1 prints under another name the name viewers use.</summary>
    /// <param name="value">The name as written.</param>
    /// <returns>The name.</returns>
    public static string NormalizeValue(string value) => value switch
    {
        "GraphPushPin" => "PushPin",
        "PaperclipTag" => "Paperclip",
        _ => value,
    };

    /// <summary>Accepts a name of one character at least, each from U+0001 to U+00FF: a byte of the name, never the null one.</summary>
    /// <param name="value">The name, without its slash.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => PdfNameRule.Validate(value, "An icon");
}
