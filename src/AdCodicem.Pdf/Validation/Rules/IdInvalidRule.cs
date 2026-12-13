using System.Globalization;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.MetadataIdInvalid"/>: the trailer's <c>/ID</c> is an array of two byte strings (ISO
/// 32000-1, Table 15, 14.4), written directly in an encrypted document.
/// </summary>
/// <remarks>
/// <para>
/// An <c>/ID</c> that is no array, an array of another length than two, or one with an element that is no string, gives no
/// identifier as ISO 32000 writes one; the reader keeps it as written. In an encrypted document, an <c>/ID</c> written as a
/// reference, or an element written as one, names an indirect object, whose strings are encrypted (7.6.2), when the standard
/// security handler computes the key from the identifier's first string before it can decrypt anything (Algorithm 2):
/// ISO 32000-2 makes it direct there (Table 15), as the Arlington model does. The strings' contents are not judged: an
/// identifier may be any bytes.
/// </para>
/// <para>
/// The trailer judged is the one the reader reads the document with, as <see cref="IdMissingRule"/> judges it; an
/// <c>/ID</c> that reads as null is that rule's. Not judged when it is written in a trailer one of the reader's limits cut,
/// what it holds past the cut being unknown, nor when it names an object a limit cut or left out of the index. One finding,
/// naming the first fault: a warning, the structure reading without the identifier (ADR 45).
/// </para>
/// </remarks>
internal sealed class IdInvalidRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.MetadataIdInvalid;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var document = context.Document;
        var reader = document.Reader;
        var trailer = document.Trailer;

        if (trailer.GetRaw(PdfName.ID) is not { } written || reader.IsWrittenInCutTrailer(PdfName.ID) ||
            (written is PdfReference reference && reader.LeftByGuard(reference)) || written.Resolve() is not { } value || value is PdfNull)
        {
            return;
        }

        var encrypted = trailer.GetRaw(PdfName.Encrypt)?.Resolve() is not (null or PdfNull) || document.IsEncrypted;

        if (Fault(reader, written, value, encrypted) is not { } fault)
        {
            return;
        }

        context.Report(
            this,
            reader.TrailerLocation >= 0 ? PdfValidationLocation.AtPosition(reader.TrailerLocation) : default,
            "The trailer's /ID " + fault + ".",
            "Write /ID in the trailer as an array of two byte strings, the first the identifier the file was created with.");
    }

    /// <summary>Says what is wrong with an <c>/ID</c> written as <paramref name="written"/>, which reads as <paramref name="value"/>, or null when nothing is.</summary>
    private static string? Fault(IO.PdfFileReader reader, PdfObject written, PdfObject value, bool encrypted)
    {
        if (value is not PdfArray array)
        {
            return "is " + RuleText.Kind(value) + ", not an array of two byte strings";
        }

        if (array.Count != 2)
        {
            return string.Create(CultureInfo.InvariantCulture, $"is an array of {array.Count} element{(array.Count == 1 ? string.Empty : "s")}, not of two byte strings");
        }

        if (encrypted && written is PdfReference named)
        {
            return string.Create(CultureInfo.InvariantCulture, $"is written as a reference to object {named.Target().Number}, where the trailer gives /Encrypt: ISO 32000-2 then makes the identifier direct, an indirect object's strings being encrypted");
        }

        for (var element = 0; element < 2; element++)
        {
            var raw = array[element];

            // An element that names an object a guard cut or left out may be a string.
            var resolved = raw.Resolve();

            if (raw is PdfReference guarded && reader.LeftByGuard(guarded))
            {
                continue;
            }

            if (resolved is not PdfString and var other)
            {
                return string.Create(CultureInfo.InvariantCulture, $"holds {RuleText.Kind(other)} as element {element}, not a byte string");
            }

            if (encrypted && raw is PdfReference)
            {
                return string.Create(CultureInfo.InvariantCulture, $"writes element {element} as a reference, where the trailer gives /Encrypt: ISO 32000-2 then makes the identifier direct, an indirect object's strings being encrypted");
            }
        }

        return null;
    }
}
