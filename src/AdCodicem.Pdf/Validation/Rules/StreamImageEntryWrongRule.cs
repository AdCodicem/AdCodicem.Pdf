using System.Globalization;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.StreamImageEntryWrong"/>: every image XObject reachable from the trailer has the entries
/// its filter requires, with values its filter allows (ISO 32000-1, 8.9.5, Table 89; 7.4.6 to 7.4.9).
/// </summary>
/// <remarks>
/// <para>
/// <c>/BitsPerComponent</c> and <c>/ColorSpace</c> are required unless the image is a mask (<c>/ImageMask true</c>) or
/// encoded with <c>JPXDecode</c>, which supplies both; a mask has 1 bit a component and no color space; a component has 1,
/// 2, 4, 8 or 16 bits; <c>CCITTFaxDecode</c> and <c>JBIG2Decode</c> encode 1 bit a component, and <c>DCTDecode</c> 8. The
/// filter that decides is the last, the one that encodes the image itself. Readers draw such an image as they guess it was
/// meant, or not at all: a warning (ADR 45). One finding per image, naming its first fault, at its object and where its
/// data starts. <c>/Width</c> and <c>/Height</c> are required whatever the filter, which the object-shape rules judge
/// (<see cref="PdfValidationRuleId.ObjectKeyMissing"/>), and so is a value of the wrong kind, which this rule passes over.
/// </para>
/// <para>
/// The rule reads the image's dictionary, never its data; an inline image is content, which M15's interpreter reads.
/// </para>
/// </remarks>
internal sealed class StreamImageEntryWrongRule : IValidationRule
{
    private static readonly PdfName Image = PdfName.Get("Image");
    private static readonly PdfName ImageMask = PdfName.Get("ImageMask");
    private static readonly PdfName ColorSpace = PdfName.Get("ColorSpace");

    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.StreamImageEntryWrong;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var reader = context.Document.Reader;

        foreach (var id in context.Graph.Streams)
        {
            if (reader.GetObject(id) is not PdfStream stream || stream.Dictionary.GetName(PdfName.Subtype) != Image)
            {
                continue;
            }

            var fault = Judge(stream.Dictionary);

            if (fault is not null && context.HasRoomFor(this))
            {
                context.Report(
                    this,
                    PdfValidationLocation.OfObject(id, stream.Data.Position >= 0 ? stream.Data.Position : null),
                    string.Create(CultureInfo.InvariantCulture, $"The image in object {id.Number} {id.Generation} {fault}"),
                    "Give the image the /BitsPerComponent and /ColorSpace its filter requires.");
            }
        }
    }

    /// <summary>Says what the image's dictionary lacks or holds wrong, or null when nothing.</summary>
    internal static string? Judge(PdfDictionary dictionary)
    {
        var filter = LastFilter(dictionary);
        var mask = dictionary.Get(ImageMask) is PdfBoolean { Value: true };
        var jpx = filter == PdfName.JPXDecode;
        var bits = dictionary.Get(PdfName.BitsPerComponent);
        var depth = bits is PdfInteger integer ? integer.Value : (long?)null;

        if (mask)
        {
            if (depth is { } maskDepth && maskDepth != 1)
            {
                return string.Create(CultureInfo.InvariantCulture, $"is a mask with /BitsPerComponent {maskDepth}, where a mask has 1.");
            }

            return dictionary.Get(ColorSpace) is null or PdfNull ? null : "is a mask with a /ColorSpace, which a mask has none of.";
        }

        if (jpx)
        {
            return null;
        }

        if (bits is null or PdfNull)
        {
            return "has no /BitsPerComponent, which an image that is no mask and not JPX-encoded requires.";
        }

        if (dictionary.Get(ColorSpace) is null or PdfNull)
        {
            return "has no /ColorSpace, which an image that is no mask and not JPX-encoded requires.";
        }

        if (depth is not { } value)
        {
            return null;
        }

        if (value is not (1 or 2 or 4 or 8 or 16))
        {
            return string.Create(CultureInfo.InvariantCulture, $"has /BitsPerComponent {value}, where a component has 1, 2, 4, 8 or 16 bits.");
        }

        if ((filter == PdfName.CCITTFaxDecode || filter == PdfName.JBIG2Decode) && value != 1)
        {
            return string.Create(CultureInfo.InvariantCulture, $"is encoded with /{filter!.Value} and has /BitsPerComponent {value}, where that filter encodes 1.");
        }

        if (filter == PdfName.DCTDecode && value != 8)
        {
            return string.Create(CultureInfo.InvariantCulture, $"is encoded with /DCTDecode and has /BitsPerComponent {value}, where that filter encodes 8.");
        }

        return null;
    }

    /// <summary>Gives the last filter <c>/Filter</c> names, abbreviations read as the filter they name, or null for none.</summary>
    private static PdfName? LastFilter(PdfDictionary dictionary)
    {
        var name = dictionary.Get(PdfName.Filter) switch
        {
            PdfName single => single,
            PdfArray { Count: > 0 } array => array.Resolved(array.Count - 1) as PdfName,
            _ => null,
        };

        return name is null ? null : FilterChain.FullName(name);
    }
}
