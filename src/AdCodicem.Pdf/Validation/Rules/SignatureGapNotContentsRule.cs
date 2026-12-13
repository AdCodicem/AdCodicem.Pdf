using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.SignatureGapNotContents"/>: the bytes a signature's range leaves out are exactly its own
/// <c>/Contents</c>.
/// </summary>
/// <remarks>
/// <para>
/// A well-formed range leaves out one gap, which must hold the signature's <c>/Contents</c> string from its <c>&lt;</c> to its
/// <c>&gt;</c>, of hexadecimal digits alone (ISO 32000-2, 12.8.1). The string is located by lexing the dictionary's own bytes
/// (<see cref="PdfDocument.GetSignatures"/>), never by looking near the gap: no gap that is exactly the string, or a
/// <c>/Contents</c> that is no hexadecimal string, is reported.
/// </para>
/// <para>
/// Whatever sits in the gap is digested by no validator, and validators disagree on what they read there — the shape of
/// signature wrapping: an error (ADR 45), some readers noticing and others not.
/// </para>
/// </remarks>
internal sealed class SignatureGapNotContentsRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.SignatureGapNotContents;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Error;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        foreach (var signature in context.Signatures)
        {
            if (signature.Defect == SignatureCoverageDefect.GapNotContents)
            {
                context.Report(
                    this,
                    SignatureFindings.LocationOf(signature),
                    $"{SignatureFindings.NameOf(signature)} leaves out bytes that are not exactly its own /Contents string of hexadecimal digits (ISO 32000-2, 12.8.1): what sits there is digested by no validator.",
                    "Treat the signature as covering nothing, and sign the document again.");
            }
        }
    }
}
