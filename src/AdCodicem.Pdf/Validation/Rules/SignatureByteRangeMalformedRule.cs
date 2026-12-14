using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.SignatureByteRangeMalformed"/>: a signature's <c>/ByteRange</c> is what ISO 32000
/// requires.
/// </summary>
/// <remarks>
/// <para>
/// The range must be pairs of non-negative integers, two pairs or more, starting at 0, ascending, not overlapping and inside
/// the file (ISO 32000-2, 12.8.1), as <see cref="PdfDocument.GetSignatures"/> weighs it: one absent, one holding a real or a
/// reference, one that runs past the file or overlaps itself is reported. A range of names or zeros is a placeholder,
/// reported by <see cref="SignatureUnsignedPlaceholderRule"/>; the legacy usage rights of PDF 1.5, which carry no range, are
/// not judged.
/// </para>
/// <para>
/// The document reads as written; what the signature covers cannot be told, and a validator that reads it anyway reads its
/// own guess: a warning (ADR 45).
/// </para>
/// </remarks>
internal sealed class SignatureByteRangeMalformedRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.SignatureByteRangeMalformed;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        foreach (var signature in context.Signatures)
        {
            if (signature.Defect == SignatureCoverageDefect.RangeMalformed)
            {
                context.Report(
                    this,
                    SignatureFindings.LocationOf(signature),
                    $"{SignatureFindings.NameOf(signature)} has a /ByteRange that is absent or not pairs of non-negative integers starting at 0, ascending, not overlapping and inside the file (ISO 32000-2, 12.8.1): what it covers cannot be told.",
                    "Sign again with a tool that writes the range over the file it signs.");
            }
        }
    }
}
