using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.SignatureForbiddenChange"/>: the revisions after a signature make no change its
/// certification or a field lock forbids.
/// </summary>
/// <remarks>
/// <para>
/// Each signature's later changes are classified by <see cref="PdfDocument.ClassifyChanges"/>, against the permissions the
/// revision it closes declares: a signature whose verdict is <see cref="PdfChangeVerdict.ForbiddenChanges"/> is reported
/// once, naming its first forbidden change and the permission it breaks. A signature whose changes are not analyzed — an
/// encrypted document, an unreliable history, a coverage undecidable or closing no revision —, or closing a revision past
/// <see cref="PdfReaderLimits.MaxSignatureClassifications"/>, is not judged.
/// </para>
/// <para>
/// Some validators notice the change and call the signature broken, some do not: the reader cannot vouch that it reads the
/// document as signed, which is M02's definition of an error (ADR 45).
/// </para>
/// </remarks>
internal sealed class SignatureForbiddenChangeRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.SignatureForbiddenChange;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Error;

    /// <inheritdoc/>
    /// <remarks>Classifying a change decodes a stream whose bytes differ between two revisions under the same filters.</remarks>
    public bool ReadsContent => true;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        foreach (var signature in context.Signatures)
        {
            var changes = context.ChangesAfter(signature);

            if (changes is { Verdict: PdfChangeVerdict.ForbiddenChanges, FirstForbidden: { } first })
            {
                context.Report(
                    this,
                    SignatureFindings.LocationOf(signature),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{SignatureFindings.NameOf(signature)} is followed by {changes.Forbidden} change(s) its permissions forbid, the first object {first.Id} ({first.Kind}, {first.Class}), which breaks {first.BrokenPermission}."),
                    "Treat what the later revisions changed as unsigned; the revision the signature closes is the one it covers.");
            }
        }
    }
}
