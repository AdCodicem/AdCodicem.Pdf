using System.Globalization;
using AdCodicem.Pdf.IO.XRef;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.FileStartXRefWrong"/>: the offset <c>startxref</c> gives holds a cross-reference
/// section — the <c>xref</c> keyword, or a cross-reference stream —, the file's newest.
/// </summary>
/// <remarks>
/// Pointing anywhere else, it leaves the file's index out of reach, and the reader rebuilds one by scanning: an
/// error, as <see cref="PdfValidationRuleId.FileStartXRefMissing"/> is (ADR 45). White space before the
/// section is not this rule's but <see cref="PdfValidationRuleId.XRefOffsetImprecise"/>'s; a section that is
/// there and cannot be read is <see cref="PdfValidationRuleId.XRefSectionMalformed"/>'s, or, a table whose only fault is
/// its trailer's, <see cref="PdfValidationRuleId.FileTrailerMissing"/>'s (#325). A revision's view whose tail holds no
/// <c>startxref</c> of its own, its chain read from its newest section (<see cref="Documents.PdfRevision.Open"/>), finds
/// there the previous revision's, which names an older section: reported too (#721).
/// </remarks>
internal sealed class StartXRefWrongRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.FileStartXRefWrong;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Error;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var structure = context.Structure;

        if (structure.StartXRef >= 0 && structure.ChainReadFrom >= 0 && structure.StartXRef != structure.ChainReadFrom)
        {
            context.Report(
                this,
                PdfValidationLocation.AtPosition(structure.StartXRefPosition),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"startxref gives offset {structure.StartXRef}, an older section than the file's newest, at offset {structure.ChainReadFrom}."),
                "Write startxref and the offset of the file's newest cross-reference section before %%EOF.");
            return;
        }

        if (structure.StartXRef < 0 || structure.Sections.Count == 0 || structure.Sections[0].State != XRefSectionState.NotFound)
        {
            return;
        }

        context.Report(
            this,
            PdfValidationLocation.AtPosition(structure.StartXRefPosition),
            string.Create(
                CultureInfo.InvariantCulture,
                $"startxref gives offset {structure.StartXRef}, which {structure.Sections[0].Fault ?? "holds no cross-reference section"}."),
            "Correct the offset startxref gives; if no section is left to point at, rewrite the file's cross-reference index.");
    }
}
