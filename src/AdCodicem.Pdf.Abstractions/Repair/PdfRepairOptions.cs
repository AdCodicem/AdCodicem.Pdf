using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <summary>How <see cref="IPdfRepairer"/> analyzes a document and applies a plan: immutable, and safe to share.</summary>
public sealed record PdfRepairOptions
{
    /// <summary>
    /// Gets the options a repair applies when none are given: conservative, refusing to invalidate a signature, its analysis
    /// checking the streams' data.
    /// </summary>
    public static PdfRepairOptions Default { get; } = new();

    /// <summary>Gets how the repaired file is written; <see cref="PdfRepairMode.Conservative"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfRepairMode"/>'s.</exception>
    public PdfRepairMode Mode
    {
        get;
        init
        {
            if (value is not (PdfRepairMode.Conservative or PdfRepairMode.Rebuild))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The mode is Conservative or Rebuild.");
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets a value indicating whether a repair that would invalidate a signature goes on, each loss reported as
    /// <see cref="Diagnostics.PdfDiagnosticCode.WriteSignatureInvalidated"/>, rather than throwing
    /// <see cref="Diagnostics.PdfSignatureInvalidationException"/>: a rebuild of a signed document, or a conservative
    /// repair whose remedies a signature's permissions forbid. Defaults to false.
    /// </summary>
    public bool AllowInvalidatingSignatures { get; init; }

    /// <summary>
    /// Gets the file identifier to write, or null — the default — to keep the document's permanent identifier and derive the
    /// changing one from the bytes written, as <see cref="PdfDocumentId"/> says: a document with no <c>/ID</c> gets one
    /// derived deterministically.
    /// </summary>
    public PdfDocumentId? DocumentId { get; init; }

    /// <summary>
    /// Gets a value indicating whether the analysis runs the structural profile's content rules, which decode every stream it
    /// reaches (<see cref="ValidationProfile.ContentRuleIds"/>). Defaults to true.
    /// </summary>
    /// <remarks>
    /// Left out, the analysis reads objects only, and costs time in proportion to them rather than to what the streams decode
    /// to. No content rule has a remedy, so the plan answers the findings it keeps as it would; but a stream the file holds
    /// whole whose data does not decode — Flate data turned corrupt, say — is not reported as lost
    /// (<see cref="PdfRepairLossKind.StreamData"/>), nor are the other findings of those rules listed as left alone. A stream
    /// the file cuts short is a fault of its structure, reported either way. The plan's <see cref="IPdfRepairPlan.Validation"/>
    /// and the report's <see cref="PdfRepairReport.SkippedRuleIds"/> name the rules left out.
    /// </remarks>
    public bool IncludeContentRules { get; init; } = true;

    /// <summary>Gives a builder that starts from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfRepairOptionsBuilder CreateBuilder() => new(new PdfRepairOptions());

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfRepairOptionsBuilder ToBuilder() => new(this);
}
