using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleIds.SignatureCheckedInPart"/>: the change rules judged every signature.
/// </summary>
/// <remarks>
/// <para>
/// The change rules (<see cref="PdfValidationRuleIds.SignatureForbiddenChange"/>,
/// <see cref="PdfValidationRuleIds.SignatureUnexplainedChange"/>) classify the changes after the oldest signed revisions
/// first, as many as <see cref="PdfReaderLimits.MaxSignatureClassifications"/> lets them: the signatures closing later ones
/// are not judged, which one finding says, with their count, at the first of them in the field tree's order. A revision
/// whose classification compares nothing — the newest, an encrypted document, an unreliable history — spends nothing.
/// </para>
/// <para>
/// Nothing is wrong with the file; what the rules say of it is said in part: information.
/// </para>
/// </remarks>
internal sealed class SignatureCheckedInPartRule : IValidationRule
{
    /// <inheritdoc/>
    public string Id => PdfValidationRuleIds.SignatureCheckedInPart;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Information;

    /// <inheritdoc/>
    /// <remarks>It says what the change rules, content rules, left: it runs and is left out with them.</remarks>
    public bool ReadsContent => true;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        if (context.Signatures.Count == 0)
        {
            return;
        }

        var (classified, unjudged, first) = context.ClassificationShortfall;

        if (first is not null)
        {
            context.Report(
                this,
                SignatureFindings.LocationOf(first),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The change rules judged the signatures closing the {classified} oldest signed revisions, as many as PdfReaderLimits.MaxSignatureClassifications lets them: {unjudged} {(unjudged == 1 ? "signature" : "signatures")} closing later ones, from this one on, {(unjudged == 1 ? "was" : "were")} not judged."),
                "Raise PdfReaderLimits.MaxSignatureClassifications to judge them.");
        }
    }
}
