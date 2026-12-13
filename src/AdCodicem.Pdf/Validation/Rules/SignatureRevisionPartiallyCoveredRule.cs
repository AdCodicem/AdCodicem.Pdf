using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.SignatureRevisionPartiallyCovered"/>: a signature covers a revision whole.
/// </summary>
/// <remarks>
/// <para>
/// A signature's covered bytes end at a revision's end — just past its <c>%%EOF</c>, with its line end or without it — and
/// leave out only its own <c>/Contents</c> (<see cref="PdfSignatureCoverage.Partial"/>): bytes covered that end before or
/// inside a revision, a second gap, or a dictionary that runs past the covered bytes are reported. A coverage the history
/// cannot place — a revision's end unknown, an unreliable history — is undecidable and not judged.
/// </para>
/// <para>
/// The document reads as written; what a viewer shows of the revision the signature reaches is partly unsigned: a warning
/// (ADR 45).
/// </para>
/// </remarks>
internal sealed class SignatureRevisionPartiallyCoveredRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.SignatureRevisionPartiallyCovered;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        foreach (var signature in context.Signatures)
        {
            var message = signature.Defect switch
            {
                SignatureCoverageDefect.BytesLeftOut => "leaves out bytes beside its own /Contents: another gap, or the end of its dictionary",
                SignatureCoverageDefect.EndsInsideRevision => "covers bytes that end at no revision's end",
                _ => null,
            };

            if (message is not null)
            {
                context.Report(
                    this,
                    SignatureFindings.LocationOf(signature),
                    $"{SignatureFindings.NameOf(signature)} {message}: part of what a viewer shows of its revision is not covered.",
                    "Sign the revision whole, its range ending at the revision's %%EOF.");
            }
        }
    }
}
