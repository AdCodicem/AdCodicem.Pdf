using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleIds.SignatureUnexplainedChange"/>: the revisions after a signature that no permission
/// restricts change nothing a viewer shows but what signing, filling in, annotating or archiving explains.
/// </summary>
/// <remarks>
/// <para>
/// An approval signature without a certification before it allows every change (ISO 32000-2, 12.8.1), and a field lock
/// restricts only its fields: each change of class <see cref="PdfChangeClass.Other"/> that breaks no permission
/// (<see cref="PdfDocument.ClassifyChanges"/>) is content a viewer shows and no signature covers — the shape of an incremental
/// saving attack. A signature followed by one or more is reported once.
/// </para>
/// <para>
/// The document reads as written, and the changes are allowed; what a reader shows as signed is not what was signed: a
/// warning (ADR 45).
/// </para>
/// </remarks>
internal sealed class SignatureUnexplainedChangeRule : IValidationRule
{
    /// <inheritdoc/>
    public string Id => PdfValidationRuleIds.SignatureUnexplainedChange;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    /// <remarks>Classifying a change decodes a stream whose bytes differ between two revisions under the same filters.</remarks>
    public bool ReadsContent => true;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        foreach (var signature in context.Signatures)
        {
            var count = 0;
            PdfObjectChange? first = null;

            foreach (var change in context.ChangesAfter(signature).Changes)
            {
                if (change.Class == PdfChangeClass.Other && change.BrokenPermission is null)
                {
                    first ??= change;
                    count++;
                }
            }

            if (first is null)
            {
                continue;
            }

            context.Report(
                this,
                SignatureFindings.LocationOf(signature),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{SignatureFindings.NameOf(signature)} is followed by {count} change(s) no signing, filling in, annotating or archiving explains, the first object {first.Id} ({first.Kind}): content a viewer shows and no signature covers."),
                "Treat what the later revisions changed as unsigned; the revision the signature closes is the one it covers.");
        }
    }
}
