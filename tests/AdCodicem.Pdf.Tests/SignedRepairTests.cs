using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Repair;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The conservative repair of signed documents (M05 slice 4, ADR 62): every byte the file had kept; a rewritten index that
/// names the newest signed revision, so that each signature goes on covering the revision it signed; an index fault the
/// signer's own revision holds left alone; a remedy that changes what a certification covers judged by M04's write guard.
/// </summary>
public sealed class SignedRepairTests
{
    private static readonly PdfRepairer Conservative = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The signed file of <see cref="SignedHistory"/>, then an update after its signed revision.</summary>
    private static byte[] SignedThenUpdated(byte[]? signed = null) =>
        SignedHistory.Update(signed ?? SignedHistory.Signed(), $"6: {SignedHistory.TextField("/V (x)")}");

    [Fact]
    public void An_update_whose_startxref_lies_is_indexed_again_after_the_signed_revision()
    {
        var input = Damage.StartXRefWrong(SignedThenUpdated());

        var (report, repaired) = Repair(input);
        using var disposal = repaired;

        report.Applied.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex)
            .Which.Revision.Should().Be(1, "the startxref that lies is the update's");
        report.Revision.Should().Be(1, "the section appended names the signed revision as its /Prev");
        CoversItsRevision(repaired, 0);
        repaired.GetRevisions(cancellationToken: Token).Revisions.Should().HaveCount(2);
    }

    [Fact]
    public void An_update_whose_size_is_wrong_is_indexed_again_after_the_signed_revision()
    {
        var input = SizeWritten(SignedThenUpdated(), 900);

        var (report, repaired) = Repair(input);
        using var disposal = repaired;

        report.Applied.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RecomputeSize).Which.Revision.Should().Be(1);
        report.Revision.Should().Be(1);
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void An_update_whose_size_leaves_the_signed_objects_past_it_is_indexed_again_after_the_signed_revision()
    {
        // The objects past /Size are the signed revision's, and the fault the update's trailer: the remedy is applied.
        var input = SizeWritten(SignedThenUpdated(), 7);

        var (report, repaired) = Repair(input);
        using var disposal = repaired;

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex && remedy.Revision == 0);
        report.Revision.Should().Be(1);
        CoversItsRevision(repaired, 0);
    }

    /// <summary>
    /// The signed revision's own index faults, each written over in place: its trailer's <c>/Size</c>, an entry of its table a
    /// byte off, its trailer's <c>/ID</c> of one string, its trailer's <c>/Root</c> written out of its key.
    /// </summary>
    public static TheoryData<string, PdfRepairRemedyKind> SignedFaults => new()
    {
        { "size", PdfRepairRemedyKind.RecomputeSize },
        { "entry", PdfRepairRemedyKind.RebuildIndex },
        { "id", PdfRepairRemedyKind.DeriveId },
        { "root", PdfRepairRemedyKind.AdoptCatalog },
    };

    [Theory]
    [MemberData(nameof(SignedFaults))]
    public void An_index_fault_the_signed_revision_holds_is_left_alone_by_a_conservative_repair(string fault, PdfRepairRemedyKind kind)
    {
        // The update's index must name the signed revision for the signature to go on covering it, and so cannot put right
        // what that revision writes.
        var signed = SignedHistory.Signed();
        var input = fault switch
        {
            "size" => SizeWritten(signed, 99),
            "entry" => EntryShifted(signed, 8),
            "root" => Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(signed).Replace("/Root 1 0 R", "/Rxxx 1 0 R", StringComparison.Ordinal)),
            _ => Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(signed).Replace("/Info 9 0 R", "/ID [(a)]  ", StringComparison.Ordinal)),
        };
        using var document = PdfDocument.Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var output = new MemoryStream();

        var report = Conservative.Apply(plan, output, cancellationToken: Token);

        plan.Remedies.Should().ContainSingle(remedy => remedy.Kind == kind && remedy.Revision == 0)
            .Which.RequiresRebuild.Should().BeTrue("the fault lies in the signed revision's bytes");
        report.Applied.Should().NotContain(remedy => remedy.Kind == kind);
        report.LeftAlone.Should().Contain(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild && exclusion.Remedy!.Kind == kind);
        output.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue("the signed bytes are kept");
    }

    [Fact]
    public void A_remedy_that_changes_an_object_of_the_signed_revision_lands_in_the_revision_appended()
    {
        // A stream the signed revision writes under a length that lies, which an approval signature lets an update change.
        var input = SignedThenUpdated(SignedHistory.Signed(extraObjects: "10: << /Length 2 >>\\nstream\\nBT ET\\nendstream", catalogEntries: "/Extra 10 0 R "));

        var (report, repaired) = Repair(input);
        using var disposal = repaired;

        report.Applied.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RecomputeStreamLength)
            .Which.Revision.Should().Be(0, "the stream is the signed revision's");
        report.Revision.Should().Be(2, "the remedy lands in the revision the update appends after the two the file has");
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void A_remedy_a_certification_forbids_is_refused_unless_the_caller_insists()
    {
        // A certification that allows no change, over a catalog that names an object the file lacks.
        var input = SignedHistory.Signed(docMdp: "1", catalogEntries: "/Extra 99 0 R ");
        using var document = PdfDocument.Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference).Which.Revision.Should().Be(0);

        FluentActions.Invoking(() => Conservative.Apply(plan, new MemoryStream(), cancellationToken: Token))
            .Should().Throw<PdfSignatureInvalidationException>().Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);

        var insisting = new PdfRepairer(new PdfRepairOptions { AllowInvalidatingSignatures = true });
        var output = new MemoryStream();
        var report = insisting.Apply(plan, output, cancellationToken: Token);

        report.Applied.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference);
        report.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteSignatureInvalidated);
        output.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue("the signed bytes are kept even so");
    }

    /// <summary>
    /// Byte ranges read from the file, each placed against the revision the update's damage follows: the section appended
    /// names the signed revision only where the range's last pair ends at its end and every integer of it is kept.
    /// </summary>
    public static TheoryData<string, bool> Ranges => new()
    {
        { "[0 {E}]", true },
        { "[0 10 20 {E-20}]", true },
        { "[0 {E-1}]", true },
        { "[0 10 {E} 0]", true },
        { "[0 {E+5}]", false },
        { "[0 5]", false },
        { "[5 0 {E}]", false },
        { "[0 10 -5 {E+5}]", false },
        { "[0 10 {E+5} -5]", false },
        { "[0 1 9223372036854775807 9223372036854775807]", false },
        { $"[{string.Concat(Enumerable.Repeat("0 {E} ", 32))}0 1]", false },
        { "[]", false },
    };

    [Theory]
    [MemberData(nameof(Ranges))]
    public void A_rewritten_index_names_the_revision_a_byte_range_ends_at(string range, bool named)
    {
        var input = Damage.StartXRefWrong(SignedHistory.Update(SignedOver(range), "6: << /Producer (Update) >>", trailer: string.Empty));

        var (report, repaired) = Repair(input);
        repaired.Dispose();

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex);
        report.Revision.Should().Be(named ? 1 : 0, named ? "the range ends at the signed revision's end" : "the range names no revision to keep");
    }

    [Fact]
    public void A_rewritten_index_names_the_newest_revision_a_signature_covers_whatever_order_the_signatures_are_listed_in()
    {
        // A second signature over the first update, listed before the first: the section the repair appends after the damaged
        // second update names the first update, which the second signature closes.
        var signed = SignedHistory.Signed();
        var countersigned = SignedHistory.Update(signed, $"""
            1: {SignedHistory.Catalog(fields: "[10 0 R 4 0 R 6 0 R]")}
            10: << /FT /Sig /T (Signature2) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 11 0 R >>
            11: {SignedFiles.Dictionary()}
            """);
        countersigned = CoverLast(countersigned);
        var input = Damage.StartXRefWrong(SignedHistory.Update(countersigned, "12: << /Producer (Update) >>"));

        var (report, repaired) = Repair(input);
        using var disposal = repaired;

        report.Revision.Should().Be(2, "the section appended names the first update, revision 1");
        repaired.GetSignatures(cancellationToken: Token).Select(signature => signature.Revision).Should().BeEquivalentTo([0, 1]);
    }

    [Theory]
    [InlineData("negative")]
    [InlineData("zero")]
    public void A_signed_revision_whose_startxref_names_no_section_is_not_named(string written)
    {
        // The signed revision's startxref written over in place, as a negative number or as 0, the header's offset, which
        // broken writers give: the history read from the rebuilt index has no section to name, and the section appended names
        // none, so that the file written opens without a rebuild.
        var signed = SignedHistory.Signed();
        var text = Encoding.Latin1.GetString(signed);
        var at = text.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
        var digits = text.IndexOf('\n', at) - at;
        var damaged = written == "zero"
            ? Damage.StartXRefWrong(signed)
            : Encoding.Latin1.GetBytes(text[..at] + "-" + new string('0', digits - 2) + "5" + text[(at + digits)..]);
        var input = Damage.StartXRefWrong(SignedThenUpdated(damaged));

        var (report, repaired) = Repair(input);
        repaired.Dispose();

        report.Revision.Should().Be(0);
    }

    private static (PdfRepairReport Report, PdfDocument Repaired) Repair(byte[] input)
    {
        using var document = PdfDocument.Open(input);
        var output = new MemoryStream();
        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);
        var bytes = output.ToArray();
        bytes.AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue("a conservative repair keeps every byte the file had");
        var repaired = PdfDocument.Open(bytes);
        repaired.WasRepaired.Should().BeFalse("the repaired file opens without repair");
        Conservative.Analyze(repaired, cancellationToken: Token).Remedies.Should().OnlyContain(remedy => remedy.RequiresRebuild, "a repaired document needs no repair again");
        return (report, repaired);
    }

    private static void CoversItsRevision(PdfDocument repaired, int revision)
    {
        var signature = repaired.GetSignatures(cancellationToken: Token).Single();
        signature.Coverage.Should().Be(PdfSignatureCoverage.WholeRevision, "the signature still covers the whole revision it signed");
        signature.Revision.Should().Be(revision);
    }

    /// <summary>The file with its last trailer's <c>/Size</c> written as <paramref name="size"/>.</summary>
    private static byte[] SizeWritten(byte[] bytes, int size)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var at = text.LastIndexOf("/Size ", StringComparison.Ordinal) + "/Size ".Length;
        var end = text.IndexOfAny([' ', '/', '>'], at);
        var written = size.ToString(CultureInfo.InvariantCulture);

        // Written in place, in as many digits as the file wrote, so that no offset moves.
        written = written.Length < end - at ? written.PadLeft(end - at, '0') : written;
        return Encoding.Latin1.GetBytes(text[..at] + written + text[end..]);
    }

    /// <summary>The file with the entry its first table gives object <paramref name="number"/> a byte further, written in place.</summary>
    private static byte[] EntryShifted(byte[] bytes, int number)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var free = text.IndexOf("0000000000 65535 f", text.IndexOf("\nxref", StringComparison.Ordinal), StringComparison.Ordinal);
        var row = free + ((text.IndexOf('\n', free) + 1 - free) * number);
        var offset = long.Parse(text.AsSpan(row, 10), CultureInfo.InvariantCulture);
        return Encoding.Latin1.GetBytes(text[..row] + (offset + 1).ToString("D10", CultureInfo.InvariantCulture) + text[(row + 10)..]);
    }

    /// <summary>
    /// A file signed as <see cref="SignedFiles.Builder"/> builds one, its signature's <c>/ByteRange</c> written as
    /// <paramref name="range"/>: <c>{E}</c>, <c>{E-20}</c>, <c>{E-1}</c> and <c>{E+5}</c> stand for the file's length and
    /// what is near it.
    /// </summary>
    private static byte[] SignedOver(string range)
    {
        byte[] Build(long end) => SignedFiles.Builder()
            .WithObject(5, $"<< {SignedFiles.Head} /ByteRange {range
                .Replace("{E}", end.ToString("D10", CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("{E-20}", (end - 20).ToString("D10", CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("{E-1}", (end - 1).ToString("D10", CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("{E+5}", (end + 5).ToString("D10", CultureInfo.InvariantCulture), StringComparison.Ordinal)} /Contents <3082ABCD> >>")
            .BuildClassic(1);

        // Built twice from a length that writes every placeholder at full width, so that the second is the file's own.
        return Build(Build(1000).Length);
    }

    /// <summary>Patches the last range slot of <paramref name="bytes"/> to cover the file but the <c>/Contents</c> after it.</summary>
    private static byte[] CoverLast(byte[] bytes)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var slot = text.LastIndexOf("/ByteRange [", StringComparison.Ordinal) + "/ByteRange ".Length;
        var start = text.IndexOf('<', text.IndexOf("/Contents", slot, StringComparison.Ordinal));
        var stop = text.IndexOf('>', start) + 1;
        var values = string.Create(CultureInfo.InvariantCulture, $"[{0:D10} {start:D10} {stop:D10} {bytes.Length - stop:D10}]");
        var patched = (byte[])bytes.Clone();
        Encoding.ASCII.GetBytes(values).CopyTo(patched, slot);
        return patched;
    }
}
