using System.Globalization;
using AdCodicem.Pdf.IO.XRef;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.XRefHybridStreamWrong"/>: each hybrid file's table names through <c>/XRefStm</c> the
/// cross-reference stream of its revision.
/// </summary>
/// <remarks>
/// ISO 32000-1 makes <c>/XRefStm</c> the offset of a cross-reference stream (Table 19), which holds the rows a hybrid file's
/// table leaves out for readers of PDF 1.4 (7.5.8.4). One that names a classic table — the table itself, another the chain
/// reads, or one the reader reads in the stream's place —, a cross-reference stream the chain reads through <c>/Prev</c>
/// or <c>startxref</c>, or what the table's own <c>/Prev</c> reaches too, leaves that stream unknown: what only it indexed is
/// found, if at all, by rebuilding the index, after which the reader cannot vouch that it reads what was written — an error
/// (ADR 45), as a section that cannot be found is (#156). So does one that names a classic table that cannot be read, whose
/// own fault is <see cref="PdfValidationRuleId.XRefSectionMalformed"/>'s, at each naming. What the table's own <c>/Prev</c>
/// reaches too is said as the chain found it once it read on: the section it read, or what held no section it could read —
/// or, where a limit cut what is there before the reading could tell, or the section count guard ended the chain there, as
/// the limit hides it —, as what the <c>/Prev</c> names too where the two name one offset, or one section through the white
/// space before it, and as what it reaches too where the section's data tells the two apart from naming it
/// (<see cref="XRefSectionRecord.PreviousReachesByAnotherOffset"/>). An <c>/XRefStm</c> whose search near the offset it
/// names stopped only where a limit cut what the <c>/Prev</c> names is the limit's, which the reader left unreported, and
/// is not judged here (#264). A stream that more
/// than one table names, as a writer that copies <c>/XRefStm</c> into the next trailer leaves it, is a stream all the same,
/// and not judged here — but where an older section's <c>/Prev</c> reaches it too, and it starts before that section, which
/// reads it again: it is an older revision's under updates appended to the file, which a later revision's <c>/Prev</c>
/// names (7.5.6), and the newer table's <c>/XRefStm</c> that the chain read it through first names no stream of its
/// revision, found wrong as the reader reported it (#330). One that starts past that section is newer than it: the
/// <c>/Prev</c> is at fault, <see cref="PdfValidationRuleId.XRefChainLoop"/>'s. So is it where that section, a classic
/// table, gives the stream a row, free or in use where the stream's reading started: the stream is that table's own
/// revision's, its stale <c>/Prev</c> looked past for the section it means,
/// <see cref="PdfValidationRuleId.XRefSectionShifted"/>'s or <see cref="PdfValidationRuleId.XRefSectionNotFound"/>'s
/// (#466).
/// </remarks>
internal sealed class HybridStreamWrongRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.XRefHybridStreamWrong;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Error;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        foreach (var section in context.Structure.Sections)
        {
            // Past the report's room, the naming is counted, its finding not written (#168).
            if (section.NamesNoStream is not { } what || !context.HasRoomFor(this))
            {
                continue;
            }

            // What the /Prev names too was looked for after the reader reported the naming, and is said as the chain found it:
            // what a limit cut there, before the reading could tell, is hidden by it, not found to hold no section.
            // Where the two links reach that section by two offsets its data tells apart from naming it, it is what the /Prev
            // reaches too.
            if (section is { NamesWhatPreviousReads: true, ReadAs: { } previous })
            {
                var verb = section.PreviousReachesByAnotherOffset ? "reaches" : "names";
                what = previous.State is XRefSectionState.Read or XRefSectionState.Relocated
                    ? $"the section its /Prev {verb} too, which the chain read through that /Prev"
                    : previous.CutByLimit
                        ? $"what its /Prev {verb} too, past the limit that cut it there"
                        : $"what its /Prev {verb} too, which holds no section the chain could read";
            }

            context.Report(
                this,
                PdfValidationLocation.AtPosition(section.NamedFrom),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The /XRefStm of the cross-reference table at offset {section.NamedFrom} names offset {context.Document.Reader.DescribeOffset(section.WrittenOffset)}, {what}, where ISO 32000-1 names the cross-reference stream of the table's revision (Table 19): what only that stream indexes is lost."),
                "Point /XRefStm at the cross-reference stream of the table's revision, or remove it when the table indexes every object of its revision.");
        }
    }
}
