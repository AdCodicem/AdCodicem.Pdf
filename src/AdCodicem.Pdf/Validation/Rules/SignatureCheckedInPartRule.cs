using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleIds.SignatureCheckedInPart"/>: the change rules judged every signature.
/// </summary>
/// <remarks>
/// <para>
/// The change rules (<see cref="PdfValidationRuleIds.SignatureForbiddenChange"/>,
/// <see cref="PdfValidationRuleIds.SignatureUnexplainedChange"/>) classify the changes after the oldest signed revisions
/// first, as many as <see cref="PdfReaderLimits.MaxSignatureClassifications"/> lets them: the signatures closing later ones
/// are not judged, nor those whose classification would have decoded a stream past
/// <see cref="PdfReaderLimits.MaxContentCheckLength"/>, which the stream rules spend first (#740): one finding says how many,
/// at the first of them in the field tree's order. A revision whose classification compares nothing — the newest, an
/// encrypted document, an unreliable history, one a call already classified — spends nothing.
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
        var (refused, firstRefused) = context.ContentShortfall;

        if (first is null && firstRefused is null)
        {
            return;
        }

        var reasons = new List<string>(2);

        if (unjudged > 0)
        {
            reasons.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{CountText.Of(unjudged, "signature", "signatures")} closing revisions past the {classified} oldest they compared, as many as PdfReaderLimits.MaxSignatureClassifications lets them"));
        }

        if (refused > 0)
        {
            reasons.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{CountText.Of(refused, "signature", "signatures")} whose changes they would have told by decoding past PdfReaderLimits.MaxContentCheckLength"));
        }

        context.Report(
            this,
            SignatureFindings.LocationOf(FirstListed(context.Signatures, first, firstRefused)),
            $"The change rules did not judge {string.Join(", nor ", reasons)}.",
            "Raise PdfReaderLimits.MaxSignatureClassifications or PdfReaderLimits.MaxContentCheckLength to judge them.");
    }

    /// <summary>Gives whichever of <paramref name="one"/> and <paramref name="other"/> the listing gives first.</summary>
    private static PdfSignatureInfo FirstListed(IReadOnlyList<PdfSignatureInfo> signatures, PdfSignatureInfo? one, PdfSignatureInfo? other)
    {
        foreach (var signature in signatures)
        {
            if (ReferenceEquals(signature, one) || ReferenceEquals(signature, other))
            {
                return signature;
            }
        }

        return (one ?? other)!;
    }
}
