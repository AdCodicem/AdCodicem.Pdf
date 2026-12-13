using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.SignatureUnsignedPlaceholder"/>: a signature — a field's value, or one <c>/Perms</c>
/// names — is a signature, not a placeholder.
/// </summary>
/// <remarks>
/// <para>
/// A tool that reserves room before it signs writes names or zeros in the <c>/ByteRange</c>, or a <c>/Contents</c> of zeros
/// (<see cref="PdfSignatureCoverage.Placeholder"/>): such a value is reported. A signature field with no value at all is an
/// empty field, which is not listed and not judged.
/// </para>
/// <para>
/// Nothing is wrong with the file; nothing is signed: information.
/// </para>
/// </remarks>
internal sealed class SignatureUnsignedPlaceholderRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.SignatureUnsignedPlaceholder;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Information;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        foreach (var signature in context.Signatures)
        {
            if (signature.Coverage == PdfSignatureCoverage.Placeholder)
            {
                context.Report(
                    this,
                    SignatureFindings.LocationOf(signature),
                    $"{SignatureFindings.NameOf(signature)} is a placeholder (names or zeros in its /ByteRange, or a /Contents of zeros): nothing is signed.",
                    null);
            }
        }
    }
}
