using System.Buffers;
using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.XRefOffsetImprecise"/>: every offset names the first byte of what it designates.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-1 counts an entry's offset "to the beginning of the object" (7.5.4), and the one <c>startxref</c> gives
/// "to the beginning of the xref keyword" (7.5.5). Microsoft Print to PDF names the line feed before each object,
/// and some tools the one before <c>xref</c>: every reader skips the white space and reads the file as intended,
/// qpdf warning only about the second. Wrong, and harmless: a warning, once for the file, with how many offsets and
/// the first of them — a writer that does it does it everywhere.
/// </para>
/// <para>
/// Sections come first, in the chain's order, then entries, by object number. Each offset that names a section short counts
/// once, as written, however many namings write it: where the section was read, where an <c>/XRefStm</c> names it again,
/// or names what its table's <c>/Prev</c> reads, through the white space before it (#156), and where a <c>/Prev</c> loops
/// back to it so (#188) — so that what is reported does not depend on which naming the chain met first, nor on whether
/// it went on to the section or left it to another link. A naming again counts wherever the stream it names was first
/// read from: at its header's first byte, or past it, inside its object number or at a <c>+</c> of the run of signs the
/// number is written with, the naming reaching the stream's header all the same (#332, #468).
/// </para>
/// </remarks>
internal sealed class OffsetImpreciseRule : IValidationRule
{
    /// <summary>The bytes an object number of a header is written with: its digits, and the signs that may precede them.</summary>
    private static readonly SearchValues<byte> SignsAndDigits = SearchValues.Create("+-0123456789"u8);

    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.XRefOffsetImprecise;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var count = 0;
        ProbeFinding? first = null;

        // The offsets counted, as written: one a /Prev and an /XRefStm both write, or two tables copy, is one offset.
        var counted = new HashSet<long>(SeededComparer.Instance);

        foreach (var section in context.Structure.Sections)
        {
            if (section.Padding <= 0)
            {
                continue;
            }

            // What a naming again reached is the section it records as read there, where the white space it falls short by
            // ends: one it reached and could not read designates nothing read, as a section that cannot be read does not
            // count where it is named; and one its table's /Prev found moved lies past what the naming crossed.
            var kind = section switch
            {
                { State: XRefSectionState.Read } => section.Kind,
                { State: XRefSectionState.NamedAgain, ReadAs: { State: XRefSectionState.Read or XRefSectionState.Relocated } read }
                    when StartsAt(context.Source, read, section.Offset + section.Padding) => read.Kind,
                _ => XRefSectionKind.Unknown,
            };

            if (kind == XRefSectionKind.Unknown || !counted.Add(section.WrittenOffset))
            {
                continue;
            }

            if (count++ == 0)
            {
                first = new ProbeFinding(
                    PdfValidationLocation.AtPosition(section.Offset),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{section.NamedBy} gives offset {section.Offset}, {CountText.Bytes(section.Padding)} before {Target(kind)}"));
            }
        }

        // A /Prev that loops back through the white space before a section the chain read names it short too, by the white
        // space it crossed (FileStructure.LoopPadding): the chain's last naming, counted where no naming before it wrote that
        // offset. One that loops back to where a section starts, or to a byte of a stream's header's object number, or to an
        // offset the chain reached no section past, or to a section the chain could not read, names none short.
        var structure = context.Structure;
        var named = context.Document.Reader.PositionOf(structure.LoopWrittenOffset);

        if (structure.LoopPadding > 0 && ReadAt(structure, structure.LoopOffset) is { } looped &&
            counted.Add(structure.LoopWrittenOffset))
        {
            if (count++ == 0)
            {
                first = new ProbeFinding(
                    PdfValidationLocation.AtPosition(named),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{structure.LoopNamedBy} gives offset {named}, {CountText.Bytes(structure.LoopPadding)} before {Target(looped.Kind)}"));
            }
        }

        var probe = context.Probe;
        count += probe.ImpreciseCount;
        first ??= probe.FirstImprecise;

        if (first is not { } example)
        {
            return;
        }

        context.Report(
            this,
            example.Location,
            count == 1
                ? $"An offset names the white space before what it designates rather than its first byte: {example.Message}."
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $"{count} offsets name the white space before what they designate rather than its first byte; the first: {example.Message}."),
            "Write each offset as the position of the first byte of what it designates.");
    }

    /// <summary>Gives what an offset that names a section of <paramref name="kind"/> designates, in words.</summary>
    private static string Target(XRefSectionKind kind) =>
        kind == XRefSectionKind.Stream ? "the header of the cross-reference stream" : "the xref keyword";

    /// <summary>
    /// Determines whether <paramref name="read"/>, a section the chain read, starts at <paramref name="start"/>, where the
    /// first token past the white space a naming again crossed starts: its first token is there, or, for a cross-reference
    /// stream whose reading started past it, that token runs on, in signs and digits alone, to where the reading started —
    /// the header's token, from its first sign or digit, which the chain tied the naming to by where its object number ends,
    /// whatever byte of that number, or of the run of signs it is written with, the reading started at (#332, #468).
    /// </summary>
    /// <remarks>
    /// The chain ties a naming to a stream's header through its object number within
    /// <see cref="PdfFileReader.HeaderNumberReach"/> bytes of where that number ends, and no more is read here, nor
    /// allocated. A naming tied past that reach — an <c>/XRefStm</c> left to a <c>/Prev</c> that read the stream again
    /// farther into its header's run of signs — is not counted, though it falls short of the header (#475).
    /// </remarks>
    private static bool StartsAt(PdfFileSource source, XRefSectionRecord read, long start)
    {
        var crossed = read.Offset + read.Padding - start;

        if (crossed == 0)
        {
            return true;
        }

        if (read.NumberEnd < 0 || crossed < 0 || crossed >= PdfFileReader.HeaderNumberReach)
        {
            return false;
        }

        using var window = source.GetWindow(start, (int)crossed);
        var token = window.Memory.Span;
        return token.Length == crossed && token.IndexOfAnyExcept(SignsAndDigits) < 0;
    }

    /// <summary>
    /// Gives the section the chain read, where it was named or found moved, that starts at <paramref name="start"/>, past
    /// the white space before it; null when none does.
    /// </summary>
    private static XRefSectionRecord? ReadAt(FileStructure structure, long start)
    {
        foreach (var section in structure.Sections)
        {
            if (section.State is XRefSectionState.Read or XRefSectionState.Relocated && section.Offset + section.Padding == start)
            {
                return section;
            }
        }

        return null;
    }
}
