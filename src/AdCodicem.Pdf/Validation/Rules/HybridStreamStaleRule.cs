using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleIds.XRefHybridStreamStale"/>: a hybrid file's stream is named through <c>/XRefStm</c> by
/// the tables of its own revision alone, or by a newer table one revision late at most.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-1 has a hybrid file's table name through <c>/XRefStm</c> the cross-reference stream of its revision, read after
/// the table's rows and before its <c>/Prev</c> (Table 19, 7.5.8.4). A writer that copies <c>/XRefStm</c> into a later
/// trailer names that stream from a newer table, and the chain reads it where that table names it, the first row given for
/// a number standing (#156). Where the chain reads sections between that table and the oldest that names the stream, the
/// revision that wrote it, the stream's rows stand over those sections': an update they make to an object the stream
/// indexes is not read, and the object reads as the stream's revision gave it. The file reads as its own trailers claim, a
/// hybrid-aware reader reading it so, with no index rebuilt and nothing lost: a warning (ADR 45), at the newer table, naming
/// the stream and the sections read between, the first of them where there are several (#321).
/// </para>
/// <para>
/// A copy one revision late — the oldest table that names the stream read right after it, no section between — earns
/// nothing: the stream's rows come before those of its own table alone, which it was written beside. A stream that three
/// tables or more name is judged once, from where the chain read it to the oldest table that names it, the revision that
/// wrote it, as its <c>/Size</c> is judged there (<see cref="SizeWrongRule"/>): the sections between are every one the
/// chain read past it, a table between that names it again among them, whose rows come after the stream's all the same.
/// Only a section the chain read, where it was named or found moved, counts: one it could not read gives no row, and a
/// naming again reads nothing. A stream that starts past the oldest table that names it is passed over, nothing judged: an
/// appended revision writes its stream, then its table, and the rule takes that table for the revision that wrote the
/// stream only where the stream lies before it. An older table's <c>/XRefStm</c> gone stale toward a newer revision's
/// stream, which the newer table names as its own, is so passed over; so are a linearized file's first-page table, which
/// names its own revision's stream written past it, and a table older than the stream that names it too, whose naming is
/// then the oldest, where a copy past updates should be reported (#473).
/// </para>
/// <para>
/// A stream that an older section's <c>/Prev</c> reads again, one that starts before that section, is an older revision's,
/// and the <c>/XRefStm</c> the chain read it through first is <see cref="PdfValidationRuleIds.XRefHybridStreamWrong"/>'s,
/// an error, whatever names it again (#330). Past a guard that ended the chain before the oldest table that names the stream
/// — <see cref="Documents.PdfReaderLimits.MaxXRefSectionCount"/>, or a section whose rows a limit stopped —, that table is
/// not read, nor its naming recorded: the stream is judged from the oldest naming the chain read, as in a file read whole,
/// which may be a copy between — the finding then names the table that copies it as the older table, and counts between
/// the sections read before that one —, and not judged where the chain read no naming past the newest. Which older table
/// names the stream is the guard's to hide, which <see cref="PdfValidationRuleIds.XRefCheckedInPart"/> says. A naming the
/// chain judged as a whole read judges it, past a guard that stopped its table's rows or cut its trailer (#264, #328), is
/// a naming all the same.
/// </para>
/// <para>
/// One pass over the sections from the oldest finds each stream's oldest naming, and, where one does, a count for each
/// section of the sections read before it says how many lie between, so that the rule costs what the chain holds, however
/// the namings of many streams nest.
/// </para>
/// </remarks>
internal sealed class HybridStreamStaleRule : IValidationRule
{
    /// <inheritdoc/>
    public string Id => PdfValidationRuleIds.XRefHybridStreamStale;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var sections = context.Structure.Sections;

        // The oldest naming again of each hybrid file's stream: the first met from the oldest section on, made only for a chain
        // that names a stream again.
        Dictionary<XRefSectionRecord, int>? oldest = null;

        for (var index = sections.Count - 1; index >= 0; index--)
        {
            if (sections[index] is { State: XRefSectionState.NamedAgain, ReadAs: { IsHybridStream: true } stream })
            {
                oldest ??= new(ReferenceEqualityComparer.Instance);
                oldest.TryAdd(stream, index);
            }
        }

        if (oldest is null)
        {
            return;
        }

        // How many sections the chain read before each record: those between two records are told by a subtraction.
        var readBefore = new int[sections.Count + 1];

        for (var index = 0; index < sections.Count; index++)
        {
            readBefore[index + 1] = readBefore[index] + (IsRead(sections[index]) ? 1 : 0);
        }

        for (var index = 0; index < sections.Count; index++)
        {
            var stream = sections[index];

            if (!stream.IsHybridStream || !IsRead(stream) || stream.NamesNoStream is not null ||
                !oldest.TryGetValue(stream, out var naming))
            {
                continue;
            }

            // The table whose /XRefStm the oldest naming records comes before it: what lies between the two is the table's own,
            // a link of its trailer that names no offset. None found leaves nothing between.
            var table = naming - 1;
            var olderFrom = sections[naming].NamedFrom;

            while (table > index && sections[table].Offset != olderFrom)
            {
                table--;
            }

            var between = readBefore[table] - readBefore[index + 1];

            // An appended revision writes its stream, then its table: a stream that starts past the oldest table that names
            // it is taken for a newer revision's, that table's /XRefStm for the stale link, not the newer's copy, and
            // passed over, a linearized file's first-page table among those, which names its own revision's stream past it
            // (#473).
            // Past the report's room, the stream is counted, its finding not written (#168): there are as many as the chain
            // reads hybrid files' streams.
            if (between <= 0 || stream.Offset > sections[table].Offset || !context.HasRoomFor(this))
            {
                continue;
            }

            // The first section read past the stream: the records between the two are of sections the chain could not read,
            // or namings again, each run of them past one stream at most, so that the walks to them cost what the chain holds.
            var first = index + 1;

            while (!IsRead(sections[first]))
            {
                first++;
            }

            context.Report(
                this,
                PdfValidationLocation.AtPosition(stream.NamedFrom),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The /XRefStm of the cross-reference table at offset {stream.NamedFrom} names the cross-reference stream at offset {stream.Offset}, which the older table at offset {olderFrom} names too: read with the newer table, the stream's rows stand over those of {Between(between, sections[first])}, and an object both give reads as the stream gives it."),
                "Name through /XRefStm only the cross-reference stream of the table's own revision: remove the /XRefStm the newer table copies from an older trailer, or point it at the stream of its own revision.");
        }
    }

    /// <summary>
    /// Determines whether the chain read <paramref name="section"/>, where it was named or found moved: a section whose rows
    /// it took, not one it could not read, nor a naming again.
    /// </summary>
    private static bool IsRead(XRefSectionRecord section) => section.State is XRefSectionState.Read or XRefSectionState.Relocated;

    /// <summary>
    /// Says the <paramref name="count"/> sections the chain read between the two namings, <paramref name="first"/> the newest
    /// of them.
    /// </summary>
    private static string Between(int count, XRefSectionRecord first)
    {
        var what = string.Create(
            CultureInfo.InvariantCulture,
            $"the cross-reference {(first.Kind == XRefSectionKind.Stream ? "stream" : "table")} at offset {first.Offset}");

        return count == 1
            ? $"{what}, which the chain read between the two"
            : $"the {CountText.Of(count, "section", "sections")} the chain read between the two, from {what} on";
    }
}
