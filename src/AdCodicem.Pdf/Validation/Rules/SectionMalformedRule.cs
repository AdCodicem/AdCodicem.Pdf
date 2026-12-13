using System.Globalization;
using AdCodicem.Pdf.IO.XRef;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.XRefSectionMalformed"/>: each cross-reference section the chain names can be read
/// whole — its subsection headers and rows, or its stream's <c>/W</c>, <c>/Index</c>, <c>/Size</c> and rows —, and no row
/// of it gives an object in use what no entry can hold.
/// </summary>
/// <remarks>
/// A section that is there and cannot be read, or that holds fewer rows than it declares, leaves objects out of the
/// index, to be found by scanning the file — the first section unreadable, the reader rebuilds the whole index —,
/// after which it cannot vouch that it reads what was written: an error (ADR 45). A section whose only fault is its trailer's
/// is <see cref="PdfValidationRuleId.FileTrailerMissing"/>'s or <see cref="PdfValidationRuleId.FileTrailerMalformed"/>'s;
/// one that cannot be read for a fault of its own is this rule's too, whatever its trailer's (#325). A section one of the
/// reader's limits cut is not
/// malformed (ADR 34): <see cref="PdfValidationRuleId.XRefCheckedInPart"/> says it was not checked whole. What the reader
/// read of such a section — a row it refused before the cut, what it met past the rows reading on to the trailer, the fault
/// a classic table cannot be read for, past which the reader read on to a trailer a limit cut (#324) — is the file's all
/// the same.
/// </remarks>
internal sealed class SectionMalformedRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.XRefSectionMalformed;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Error;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        foreach (var section in context.Structure.Sections)
        {
            // A section a limit stopped the reader reading is unknown past the cut, not malformed; what the reader read of
            // it — rows before the cut, what lay past them on the way to the trailer — is the file's, and so is the fault a
            // classic table cannot be read for, met before a limit cut the trailer it was read on to (#324).
            // A stream an older section's /Prev read again is judged at that reading (XRefSectionRecord.ReadAgainBy).
            if ((section.CutByLimit && section.State is not (XRefSectionState.Read or XRefSectionState.Relocated) &&
                    section.Kind != XRefSectionKind.Table) ||
                section.ReadAgainBy is not null)
            {
                continue;
            }

            // A section that cannot be read for a fault of its own is so whatever its trailer's fault, which has its own
            // finding; one whose only fault is its trailer's has that finding alone (#325).
            var unreadable = section.State == XRefSectionState.Malformed &&
                (section.Fault is not null || section.TrailerFault == XRefTrailerFault.None);
            // A section read whole is faulty for what it lacks, or else for the first row it refused; one that cannot be read
            // is so for what stopped it, which a refused row never is.
            var readFault = section.Fault ?? section.RefusedRow;
            var faulty = section.State is XRefSectionState.Read or XRefSectionState.Relocated && readFault is not null;

            // Past the report's room, the section is counted, its finding not written (#168).
            if ((!unreadable && !faulty) || !context.HasRoomFor(this))
            {
                continue;
            }

            var kind = section.Kind == XRefSectionKind.Stream ? "stream" : "table";
            var said = unreadable ? section.Fault : readFault;
            var fault = said is null ? string.Empty : ": " + said;

            context.Report(
                this,
                PdfValidationLocation.AtPosition(section.Offset),
                unreadable
                    ? string.Create(CultureInfo.InvariantCulture, $"The cross-reference {kind} at offset {section.Offset} cannot be read{fault}.")
                    : string.Create(CultureInfo.InvariantCulture, $"The cross-reference {kind} at offset {section.Offset} is malformed{fault}."),
                "Rewrite the cross-reference section; a rewrite of the whole file rebuilds it from the objects.");
        }
    }
}
