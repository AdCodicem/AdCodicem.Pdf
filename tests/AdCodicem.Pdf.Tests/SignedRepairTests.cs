using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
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
    /// byte off, its trailer's <c>/Root</c> written out of its key.
    /// </summary>
    public static TheoryData<string, PdfRepairRemedyKind> SignedFaults => new()
    {
        { "size", PdfRepairRemedyKind.RecomputeSize },
        { "entry", PdfRepairRemedyKind.RebuildIndex },
        { "root", PdfRepairRemedyKind.AdoptCatalog },
    };

    [Fact]
    public void An_identifier_the_signed_revision_writes_wrong_is_answered_by_an_update_after_it()
    {
        // The trailer the reader reads with is the update's, whose /ID every update writes: the signed bytes need not change.
        var input = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(SignedHistory.Signed()).Replace("/Info 9 0 R", "/ID [(a)]  ", StringComparison.Ordinal));

        var (report, repaired) = Repair(input);
        using var disposal = repaired;

        report.Applied.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.DeriveId)
            .Which.RequiresRebuild.Should().BeFalse("the update's own trailer answers the finding");
        report.Revision.Should().Be(1, "the update follows the signed revision, the history kept");
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void An_identifier_beside_a_catalog_the_signed_revision_lost_is_carried_by_the_catalog_the_reader_adopted()
    {
        // The catalog's remedy is left to a rebuild, the fault being the signed revision's; the catalog the reader adopted is
        // written again to carry the identifier.
        var text = Encoding.Latin1.GetString(SignedHistory.Signed());
        var input = Encoding.Latin1.GetBytes(text.Replace("/Root 1 0 R", "/Rxxx 1 0 R", StringComparison.Ordinal).Replace("/Info 9 0 R", "/ID [(a)]  ", StringComparison.Ordinal));

        var (report, repaired) = Repair(input);
        using var disposal = repaired;

        report.Applied.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.DeriveId);
        report.LeftAlone.Should().Contain(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild && exclusion.Remedy!.Kind == PdfRepairRemedyKind.AdoptCatalog);
        report.Revision.Should().Be(1);
        CoversItsRevision(repaired, 0);
    }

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
            _ => Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(signed).Replace("/Root 1 0 R", "/Rxxx 1 0 R", StringComparison.Ordinal)),
        };
        using var document = new PdfReader().Open(input);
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
    public void An_index_written_again_from_a_count_is_left_to_a_rebuild_in_a_signed_document()
    {
        // After the signed revision, more updates, each giving a /Size too high, than the validation keeps findings, then one
        // whose /Size leaves objects in use above it: that one is counted past the cap, and no finding places it, so the
        // conservative repair cannot tell it from a fault the signed revision holds.
        var updates = new Validation.PdfValidatorOptions().FindingCapacity + 1;
        var input = new MemoryStream();
        input.Write(SignedHistory.Signed());

        for (var update = 0; update <= updates; update++)
        {
            var text = Encoding.Latin1.GetString(input.ToArray());
            var at = text.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
            var previous = long.Parse(text.AsSpan(at, text.IndexOf('\n', at) - at), CultureInfo.InvariantCulture);
            var position = input.Position;
            input.Write("900 0 obj\n<< >>\nendobj\n"u8);
            var section = input.Position;
            input.Write(Encoding.ASCII.GetBytes(string.Create(
                CultureInfo.InvariantCulture,
                $"xref\n900 1\n{position:D10} 00000 n \ntrailer\n<< /Size {(update < updates ? 2000 : 3)} /Root 1 0 R /Prev {previous} >>\nstartxref\n{section}\n%%EOF\n")));
        }

        using var document = new PdfReader().Open(input.ToArray());
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Validation.Contains(Validation.PdfValidationRuleId.XRefObjectPastSize).Should().BeTrue();
        plan.Validation.Findings.Should().NotContain(finding => finding.RuleId.Value == Validation.PdfValidationRuleIds.XRefObjectPastSize);

        var report = Conservative.Apply(plan, new MemoryStream(), cancellationToken: Token);

        plan.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex)
            .Which.RequiresRebuild.Should().BeTrue("no finding says the fault lies after the signed revision");
        report.Applied.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex);
        report.LeftAlone.Should().Contain(exclusion =>
            exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild && exclusion.Remedy!.Kind == PdfRepairRemedyKind.RebuildIndex);
    }

    [Fact]
    public void A_page_tree_derived_again_from_a_count_lands_in_an_update_after_the_signed_revision()
    {
        // An update after the signed revision whose page tree lies about its count, behind more references to nothing than the
        // validation keeps findings: the tree is derived again from the count, in the update, as one a kept finding asks for.
        var references = new Validation.PdfValidatorOptions().FindingCapacity + 10;
        var objects = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"1: {SignedHistory.Catalog(entries: "/Extra 900 0 R ")}\n")
            .Append("2: << /Type /Pages /Kids [3 0 R] /Count 7 >>\n")
            .Append("900: [").AppendJoin(' ', Enumerable.Range(1000, references).Select(number => $"{number} 0 R")).Append("]\n");

        for (var index = 0; index < references; index++)
        {
            objects.Append(CultureInfo.InvariantCulture, $"{1000 + index}: [{10_000 + index} 0 R]\n");
        }

        var input = SignedHistory.Update(SignedHistory.Signed(), objects.ToString());
        using var document = new PdfReader().Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Validation.Findings.Should().NotContain(finding => finding.RuleId.Value.StartsWith("page-tree.", StringComparison.Ordinal));

        var output = new MemoryStream();

        // Not through Repair: the ten references to nothing past the cap are left to a repair of the repaired document.
        var report = Conservative.Apply(plan, output, cancellationToken: Token);

        using var repaired = new PdfReader().Open(output.ToArray());
        plan.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree)
            .Which.RequiresRebuild.Should().BeFalse("the tree is derived again in the update, whatever revision it lies in");
        report.Applied.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        repaired.Trailer.GetDictionary(PdfName.Root).GetDictionary(PdfName.Pages).GetInteger(PdfName.Count)
            .Should().Be(1);
        CoversItsRevision(repaired, 0);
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
        using var document = new PdfReader().Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference).Which.Revision.Should().Be(0);

        FluentActions.Invoking(() => Conservative.Apply(plan, new MemoryStream(), cancellationToken: Token))
            .Should().Throw<PdfSignatureInvalidationException>().Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);

        var insisting = new PdfRepairer(new PdfRepairOptions { AllowInvalidatingSignatures = true });
        var output = new MemoryStream();
        var report = insisting.Apply(plan, output, cancellationToken: Token);

        report.Applied.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference);
        report.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteSignatureInvalidated);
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
    [InlineData("object")]
    [InlineData("past")]
    public void A_signed_revision_whose_startxref_names_no_section_is_not_named(string written)
    {
        // The signed revision's startxref written over in place, as a negative number, as 0, the header's offset, which
        // broken writers give, as the offset of an object, or past the revision's end, its signature covering the revision
        // grown by the longer number (#807): the history read from the rebuilt index has no section to name, and the section
        // appended names none, so that the file written opens without a rebuild.
        var signed = SignedHistory.Signed();
        var text = Encoding.Latin1.GetString(signed);
        var at = text.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
        var digits = text.IndexOf('\n', at) - at;
        var damaged = written switch
        {
            "zero" => Damage.StartXRefWrong(signed),
            "object" => Encoding.Latin1.GetBytes(
                text[..at] + text.IndexOf("3 0 obj", StringComparison.Ordinal).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0') + text[(at + digits)..]),
            "past" => SignedFiles.Cover(Encoding.Latin1.GetBytes(text[..at] + "99999999" + text[(at + digits)..]), signed.Length + 8 - digits),
            _ => Encoding.Latin1.GetBytes(text[..at] + "-" + new string('0', digits - 2) + "5" + text[(at + digits)..]),
        };
        var input = Damage.StartXRefWrong(SignedThenUpdated(damaged));

        var (report, repaired) = Repair(input);
        repaired.Dispose();

        report.Revision.Should().Be(0);
    }

    [Fact]
    public void A_rewritten_index_after_a_signed_revision_restates_none_of_its_rows()
    {
        // A validator places a signature in the newest revision whose section lists its dictionary (#801): the section appended
        // lists the update's text field, which the signed revision's index places elsewhere, and none of the signed objects.
        // Object 10 is a gap the signed revision's table lists free, which the section does not free again.
        var input = Damage.StartXRefWrong(SignedThenUpdated(SignedHistory.Signed(extraObjects: "11: << /Extra true >>")));

        var (report, repaired) = Repair(input, out var written);
        using var disposal = repaired;

        report.Revision.Should().Be(1);
        var rows = AppendedRows(written, input.Length);
        rows.Keys.Should().BeEquivalentTo([0, 6], "only the text field the update wrote again is placed elsewhere than the signed revision places it");
        rows[6].Should().Be((Encoding.Latin1.GetString(input).LastIndexOf("6 0 obj", StringComparison.Ordinal), 0, 'n'));
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void A_signed_revision_whose_rows_name_the_white_space_before_each_header_is_not_restated_by_a_rewritten_index()
    {
        // Every row of the signed revision names the line feed before its object, and the update's /Size lies: the index the
        // reader reads with takes the rows as written, which the section compares first, so that it restates none of them,
        // though it would list each at its header (#846).
        var input = SizeWritten(SignedThenUpdated(RowsShifted(SignedHistory.Signed(), -1)), 900);

        var (report, repaired) = Repair(input, out var written);
        using var disposal = repaired;

        report.Revision.Should().Be(1);
        AppendedRows(written, input.Length).Keys.Should().BeEquivalentTo([0, 6], "the signed revision's rows stay as it wrote them");
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void A_signed_revision_whose_rows_name_the_white_space_before_each_header_is_not_restated_after_a_rebuild()
    {
        // Every row of the signed revision names the line feed before its object, and the update's startxref lies: the rebuilt
        // index finds each header itself, a byte past the row, which names the same header all the same (#855).
        var input = Damage.StartXRefWrong(SignedThenUpdated(RowsShifted(SignedHistory.Signed(), -1)));

        var (report, repaired) = Repair(input, out var written);
        using var disposal = repaired;

        report.Revision.Should().Be(1);
        var rows = AppendedRows(written, input.Length);
        rows.Keys.Should().BeEquivalentTo([0, 6], "only the text field the update wrote again is placed elsewhere than the signed revision places it");
        rows[6].Should().Be((Encoding.Latin1.GetString(input).LastIndexOf("6 0 obj", StringComparison.Ordinal), 0, 'n'));
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void An_object_the_signed_revision_places_in_an_object_stream_and_an_update_places_back_at_its_first_definition_is_listed()
    {
        // Revision 0 writes object 9 first in the file; revision 1, signed and indexed by a stream, moves 9 into object stream
        // 10; revision 2's table places 9 back at its first definition, under a /Size that lies. The signed revision's row is a
        // compressed one, whose offset field of 0 names the file's header, past whose comments 9's header starts: it names no
        // header, and the section lists 9 where revision 2 places it.
        var first = new TestSupport.TestPdfBuilder()
            .WithObject(9, "<< /Producer (First) >>")
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .WithObject(4, "<< /FT /Sig /T (Signature1) /V 5 0 R >>")
            .WithObject(5, SignedFiles.Dictionary())
            .BuildClassic(1, trailerEntries: "/Info 9 0 R");
        var moved = StreamUpdate(first, 10, [(9, "<< /Producer (Second) >>")], size: 21);
        var signed = SignedFiles.Cover(moved, moved.Length);
        var text = Encoding.Latin1.GetString(signed);
        var definition = text.IndexOf("9 0 obj", StringComparison.Ordinal);
        var previous = text[(text.LastIndexOf("startxref", StringComparison.Ordinal) + "startxref".Length)..].Trim().Split('\n')[0];
        var input = Encoding.Latin1.GetBytes(text + string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n9 1\n{definition:D10} 00000 n \ntrailer\n<< /Size 900 /Root 1 0 R /Info 9 0 R /Prev {previous} >>\nstartxref\n{text.Length}\n%%EOF\n"));

        var (report, repaired) = Repair(input);
        using var disposal = repaired;

        report.Revision.Should().Be(2);
        repaired.GetObject(new Objects.PdfObjectId(9)).Should().BeOfType<Objects.PdfDictionary>()
            .Which.GetRaw(Objects.PdfName.Get("Producer"))!.AsText().Should().Be("First", "revision 2 places object 9 at its first definition");
        CoversItsRevision(repaired, 1);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(65_535, 65_535)]
    public void An_object_the_signed_revision_has_in_use_and_the_rebuilt_index_lacks_is_listed_free_after_it(int generation, int freed)
    {
        // Object 10's row in the signed revision names bytes no object header starts, which the rebuild's scan does not find:
        // listed free, under the next generation — none past 65,535 —, so that the chain the section names gives it back to
        // no reader.
        var signed = SignedHistory.Signed(extraObjects: "10: << /Lost true >>");
        var text = Encoding.Latin1.GetString(signed).Replace("10 0 obj", "%0 0 obj", StringComparison.Ordinal);
        var row = text.IndexOf("0000000000 65535 f", StringComparison.Ordinal) + (20 * 10) + 11;
        signed = Encoding.Latin1.GetBytes(text[..row] + generation.ToString("D5", CultureInfo.InvariantCulture) + text[(row + 5)..]);
        var input = Damage.StartXRefWrong(SignedThenUpdated(signed));

        var (report, repaired) = Repair(input, out var written);
        using var disposal = repaired;

        report.Revision.Should().Be(1);
        var rows = AppendedRows(written, input.Length);
        rows[10].Should().Be((0, freed, 'f'), "the rebuilt index lacks the object the signed revision has in use");
        rows[0].Should().Be((10, 65_535, 'f'), "object 0 heads the free list");
        repaired.GetObject(new Objects.PdfObjectId(10)).Should().BeOfType<Objects.PdfNull>();
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void An_object_the_signed_revision_holds_and_the_reader_cannot_produce_is_not_dropped_by_an_update_after_it()
    {
        // Object 10, which the signed revision's catalog names, leads to bytes that hold no object; the update's entry for
        // its text field is a byte off. Nulling object 10 would change, after the signed revision, what the signature covers: it is left as it is.
        var signed = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(SignedHistory.Signed(extraObjects: "10: << /A 1 >>", catalogEntries: "/Extra 10 0 R "))
            .Replace("10 0 obj", "%0 0 obj", StringComparison.Ordinal));
        var input = UpdatedEntryShifted(SignedThenUpdated(signed));
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex, "the update's own fault is put right");
        report.LeftAlone.Should().Contain(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild && exclusion.Remedy!.Kind == PdfRepairRemedyKind.RebuildIndex);
        report.Losses.Should().NotContain(loss => loss.Kind == PdfRepairLossKind.ObjectContent);
        Encoding.Latin1.GetString(output.ToArray(), input.Length, (int)output.Length - input.Length).Should().NotContain("10 0 obj");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void An_object_the_reader_cannot_produce_where_the_update_after_the_signed_revision_starts_is_dropped(int leading)
    {
        // Bytes before the header, where leading says so; then the signed revision, and an update whose first object, number
        // 10, starts where the signed revision ends and leads to bytes that hold no object.
        var unsigned = Encoding.Latin1.GetBytes(new string('x', leading) + Encoding.Latin1.GetString(SignedHistory.Signed()));
        var signed = SignedFiles.Cover(unsigned, unsigned.Length);
        var text = Encoding.Latin1.GetString(signed);
        var previous = text[(text.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length)..].Split('\n')[0];
        var update = new StringBuilder("%0 0 obj\n<< /A 1 >>\nendobj\n");
        var table = signed.Length - leading + update.Length;
        update.Append(CultureInfo.InvariantCulture, $"xref\n10 1\n{signed.Length - leading:D10} 00000 n \ntrailer\n<< /Size 11 /Root 1 0 R /Info 9 0 R /Prev {previous} >>\nstartxref\n{table}\n%%EOF\n");
        var input = Encoding.Latin1.GetBytes(text + update);

        var (report, repaired) = Repair(input);
        using var disposal = repaired;

        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.ObjectContent)
            .Which.Position.Should().Be(signed.Length, "the update after the signed revision starts where it ends, counted from the file's start");
        repaired.GetObject(new Objects.PdfObjectId(10)).Should().BeOfType<Objects.PdfNull>();
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void An_object_the_signed_revision_places_past_its_end_is_not_dropped_by_an_update_after_it()
    {
        // The signed revision's own row for object 10 names a place past the file's end; the update's entry for its text field
        // is a byte off. The row is the signed revision's, wherever it points: nulling object 10 would change it.
        var text = Encoding.Latin1.GetString(SignedHistory.Signed(extraObjects: "10: << /A 1 >>", catalogEntries: "/Extra 10 0 R "));
        var free = text.IndexOf("0000000000 65535 f", text.IndexOf("\nxref", StringComparison.Ordinal), StringComparison.Ordinal);
        var row = free + ((text.IndexOf('\n', free) + 1 - free) * 10);
        var input = UpdatedEntryShifted(SignedThenUpdated(Encoding.Latin1.GetBytes(text[..row] + "0000099999" + text[(row + 10)..])));
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex, "the update's own fault is put right");
        report.Losses.Should().NotContain(loss => loss.Kind == PdfRepairLossKind.ObjectContent);
        Encoding.Latin1.GetString(output.ToArray(), input.Length, (int)output.Length - input.Length).Should().NotContain("10 0 obj");
    }

    [Fact]
    public void An_object_an_update_after_the_signed_revision_defines_again_and_the_reader_cannot_produce_is_dropped()
    {
        // The signed revision and the update after it each define object 10 at bytes that hold no object. The row the reader
        // reads with is the update's, not the signed revision's: the object is dropped, the signed revision's bytes kept.
        var signed = Encoding.Latin1.GetString(SignedHistory.Signed(extraObjects: "10: << /A 1 >>", catalogEntries: "/Extra 10 0 R "))
            .Replace("10 0 obj", "%0 0 obj", StringComparison.Ordinal);
        var updated = Encoding.Latin1.GetString(SignedHistory.Update(Encoding.Latin1.GetBytes(signed), "10: << /B 1 >>"));
        var at = updated.LastIndexOf("10 0 obj", StringComparison.Ordinal);
        var input = Encoding.Latin1.GetBytes(updated[..at] + "%0 0 obj" + updated[(at + "10 0 obj".Length)..]);
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.ObjectContent).Which.Position.Should().Be(at);
        output.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue("the signed bytes are kept");
        using var repaired = new PdfReader().Open(output.ToArray());
        repaired.GetObject(new Objects.PdfObjectId(10)).Should().BeOfType<Objects.PdfNull>();
    }

    [Fact]
    public void A_number_the_signed_revision_and_the_index_both_leave_free_is_not_listed_again()
    {
        // Object 10 is a gap the signed revision's table lists free, and the index, read through the update whose /Size lies,
        // holds that free row too: the section names the signed revision, which frees it already.
        var input = SizeWritten(SignedThenUpdated(SignedHistory.Signed(extraObjects: "11: << /Extra true >>")), 900);

        var (report, repaired) = Repair(input, out var written);
        using var disposal = repaired;

        report.Revision.Should().Be(1);
        using (var document = new PdfReader().Open(input))
        {
            document.Reader.Index.TryGet(10, out var entry).Should().BeTrue();
            entry.Kind.Should().Be(IO.XRef.XRefEntryKind.Free, "the index holds the gap's free row");
        }

        AppendedRows(written, input.Length).Keys.Should().NotContain(10);
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void An_object_the_update_after_the_signed_revision_freed_stays_free_after_a_rewritten_index()
    {
        // The update frees object 10, which the signed revision defines, and writes a /Size that lies: the section appended
        // names the signed revision, past the update's own section, and must free the object again.
        var signed = SignedHistory.Signed(extraObjects: "10: << /Dropped true >>");
        var input = SizeWritten(SignedHistory.Update(signed, $"6: {SignedHistory.TextField("/V (x)")}", freed: [10]), 900);

        var (report, repaired) = Repair(input, out var written);
        using var disposal = repaired;

        report.Revision.Should().Be(1);
        AppendedRows(written, input.Length)[10].Should().Be((0, 1, 'f'), "the index read through the update frees the object");
        repaired.GetObject(new Objects.PdfObjectId(10)).Should().BeOfType<Objects.PdfNull>();
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void A_rewritten_index_after_a_signed_revision_indexed_by_a_stream_is_a_stream_that_restates_none_of_its_rows()
    {
        // The signed revision indexes its objects with a cross-reference stream, object 6 in an object stream.
        var built = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).WithObject(6, "<< /Extra true >>").BuildWithXRefStream(1, compressedObjects: [6]);
        var input = SizeWritten(SignedHistory.Update(SignedFiles.Cover(built, built.Length), "9: << /Producer (Update) >>", trailer: string.Empty), 900);

        var (report, repaired) = Repair(input, out _);
        using var disposal = repaired;

        report.Revision.Should().Be(1);
        var appended = repaired.GetRevisions(cancellationToken: Token).Revisions[^1];
        appended.Sections.Should().ContainSingle().Which.Kind.Should().Be(PdfXRefSectionKind.Stream, "the signed revision's section is a stream");
        ListedByStream(appended.Trailer!).Should().NotContain([1, 2, 3, 4, 5, 6], "the signed revision places each of its objects where the rebuilt index does");
        ListedByStream(appended.Trailer!).Should().Contain(9);
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void A_member_the_signed_revision_places_in_an_object_stream_an_update_breaks_is_left_to_that_revision()
    {
        // The signed revision places objects 6 and 7 in an object stream; the update defines that stream again, its header
        // ending after 6, the first of the 2 objects its /N declares. The rows of 6 and 7 are the signed revision's, naming the
        // broken stream: the update writes 6 again no more than it drops 7, and the stream's fault is left to a rebuild (#856).
        var built = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).WithObject(6, "<< /Extra true >>").WithObject(7, "<< /Extra 7 >>")
            .BuildWithXRefStream(1, compressedObjects: [6, 7]);
        var text = Encoding.Latin1.GetString(built);
        var holder = System.Text.RegularExpressions.Regex.Match(text, @"(\d+) 0 obj\s*<<\s*/Type /ObjStm").Groups[1].Value;
        var input = SignedHistory.Update(SignedFiles.Cover(built, built.Length), $"{holder}: {SignedHistory.Stream("6 0 << /Extra false >>", "/Type /ObjStm /N 2 /First 4")}", trailer: string.Empty);

        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Should().NotContain(remedy => remedy.Finding.RuleId.Value == Validation.PdfValidationRuleIds.XRefObjectStreamBroken);
        report.LeftAlone.Should().ContainSingle(exclusion => exclusion.Finding.RuleId.Value == Validation.PdfValidationRuleIds.XRefObjectStreamBroken)
            .Which.Reason.Should().Be(PdfRepairExclusionReason.NeedsRebuild, "the signed revision's rows go on naming the broken stream");
        report.LeavesFaults.Should().BeTrue();
        report.Losses.Should().NotContain(loss => loss.Kind == PdfRepairLossKind.ObjectContent && loss.Description.Contains("dropped", StringComparison.Ordinal));
        report.Applied.Should().BeEmpty();
        report.Revision.Should().BeNull("a repair that applies no remedy appends no revision (#863)");
        report.BytesWritten.Should().Be(input.Length);
        output.ToArray().Should().Equal(input, "the file is written as it is");
        using var repaired = new PdfReader().Open(output.ToArray());
        CoversItsRevision(repaired, 0);
        Conservative.Analyze(repaired, cancellationToken: Token).Remedies
            .Should().Contain(remedy => remedy.Finding.RuleId.Value == Validation.PdfValidationRuleIds.XRefObjectStreamBroken, "what the report leaves is still there");
    }

    [Fact]
    public void Only_the_broken_object_stream_whose_members_the_signed_revision_places_is_left_to_that_revision()
    {
        // The update, indexed by its own cross-reference stream, breaks the signed revision's object stream and writes a
        // second one, 30, whose header places 21 past its data: the signed revision's rows name only the first.
        var built = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).WithObject(6, "<< /Extra true >>").WithObject(7, "<< /Extra 7 >>")
            .BuildWithXRefStream(1, compressedObjects: [6, 7]);
        var signed = SignedFiles.Cover(built, built.Length);
        var holder = int.Parse(System.Text.RegularExpressions.Regex.Match(Encoding.Latin1.GetString(signed), @"(\d+) 0 obj\s*<<\s*/Type /ObjStm").Groups[1].Value, CultureInfo.InvariantCulture);
        var input = StreamIndexedUpdate(signed, holder);
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Should().ContainSingle(remedy => remedy.Finding.RuleId.Value == Validation.PdfValidationRuleIds.XRefObjectStreamBroken)
            .Which.Object!.Value.Number.Should().Be(30, "no row of the signed revision names stream 30");
        report.LeftAlone.Should().ContainSingle(exclusion => exclusion.Finding.RuleId.Value == Validation.PdfValidationRuleIds.XRefObjectStreamBroken)
            .Which.Remedy!.Object!.Value.Number.Should().Be(holder);
        var appended = Encoding.Latin1.GetString(output.ToArray(), input.Length, (int)output.Length - input.Length);
        System.Text.RegularExpressions.Regex.IsMatch(appended, "(?m)^20 0 obj").Should().BeTrue("the member of stream 30 is written again");
        using var repaired = new PdfReader().Open(output.ToArray());
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void Another_fault_of_an_object_stream_left_to_the_signed_revision_is_still_repaired()
    {
        // The update's row places the broken stream a byte past its header: that row is the update's, and the index written
        // again places the stream where it is, whatever the signed revision's rows leave of its fault.
        var built = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).WithObject(6, "<< /Extra true >>").WithObject(7, "<< /Extra 7 >>")
            .BuildWithXRefStream(1, compressedObjects: [6, 7]);
        var signed = SignedFiles.Cover(built, built.Length);
        var holder = int.Parse(System.Text.RegularExpressions.Regex.Match(Encoding.Latin1.GetString(signed), @"(\d+) 0 obj\s*<<\s*/Type /ObjStm").Groups[1].Value, CultureInfo.InvariantCulture);
        using var document = new PdfReader().Open(StreamIndexedUpdate(signed, holder, shift: 1));

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Applied.Should().ContainSingle(remedy => remedy.Finding.RuleId.Value == Validation.PdfValidationRuleIds.XRefEntryUnconfirmed)
            .Which.Object!.Value.Number.Should().Be(holder);
        report.LeftAlone.Should().ContainSingle(exclusion => exclusion.Finding.RuleId.Value == Validation.PdfValidationRuleIds.XRefObjectStreamBroken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_member_an_update_places_in_an_object_stream_left_to_the_signed_revision_is_not_written_again(bool unproduced)
    {
        // The update defines the signed revision's object stream again with 6 and a member of its own, 20, its header ending
        // before the third object its /N declares. The stream's fault is left to the signed revision, and no other remedy asks
        // for the index: the repair writes nothing, 20 included, nor 21, which the update's row places past the header (#863).
        var built = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).WithObject(6, "<< /Extra true >>").WithObject(7, "<< /Extra 7 >>")
            .BuildWithXRefStream(1, compressedObjects: [6, 7]);
        var signed = SignedFiles.Cover(built, built.Length);
        var holder = int.Parse(System.Text.RegularExpressions.Regex.Match(Encoding.Latin1.GetString(signed), @"(\d+) 0 obj\s*<<\s*/Type /ObjStm").Groups[1].Value, CultureInfo.InvariantCulture);
        var input = MemberUpdate(signed, holder, unproduced: unproduced);
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.LeftAlone.Should().ContainSingle(exclusion => exclusion.Finding.RuleId.Value == Validation.PdfValidationRuleIds.XRefObjectStreamBroken);
        report.Applied.Should().BeEmpty();
        report.Revision.Should().BeNull();
        report.Losses.Should().NotContain(loss => loss.Description.Contains("dropped", StringComparison.Ordinal), "what the signed revision's stream holds is left to it");
        output.ToArray().Should().Equal(input, "nothing the report applies asks for a byte of its own");
    }

    [Fact]
    public void A_member_an_update_places_in_an_object_stream_left_to_the_signed_revision_stays_out_of_an_update_another_remedy_writes()
    {
        // The update of the test above, with a stream, 21, whose /Length lies: the update writes it again, and leaves 20 where
        // its row places it, no index written again (#863).
        var built = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).WithObject(6, "<< /Extra true >>").WithObject(7, "<< /Extra 7 >>")
            .BuildWithXRefStream(1, compressedObjects: [6, 7]);
        var signed = SignedFiles.Cover(built, built.Length);
        var holder = int.Parse(System.Text.RegularExpressions.Regex.Match(Encoding.Latin1.GetString(signed), @"(\d+) 0 obj\s*<<\s*/Type /ObjStm").Groups[1].Value, CultureInfo.InvariantCulture);
        var input = MemberUpdate(signed, holder, lying: true);
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Should().ContainSingle().Which.Kind.Should().Be(PdfRepairRemedyKind.RecomputeStreamLength);
        report.Revision.Should().Be(2, "the update follows the file's two revisions");
        var appended = Encoding.Latin1.GetString(output.ToArray(), input.Length, (int)output.Length - input.Length);
        System.Text.RegularExpressions.Regex.IsMatch(appended, "(?m)^21 0 obj").Should().BeTrue();
        System.Text.RegularExpressions.Regex.IsMatch(appended, "(?m)^20 0 obj").Should().BeFalse("no index is written again to drop 20's row");
    }

    /// <summary>
    /// <paramref name="signed"/>, then an update indexed by an uncompressed cross-reference stream, 31: object stream
    /// <paramref name="holder"/> defined again, its header ending after 6, its row <paramref name="shift"/> bytes from it, and
    /// object stream 30 holding 20 and 21, 21 past its data.
    /// </summary>
    private static byte[] StreamIndexedUpdate(byte[] signed, int holder, int shift = 0)
    {
        var text = new StringBuilder(Encoding.Latin1.GetString(signed));
        var previous = text.ToString()[(text.ToString().LastIndexOf("startxref", StringComparison.Ordinal) + "startxref".Length)..].Trim();
        previous = previous[..previous.IndexOfAny(['\r', '\n'])];
        var held = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"{holder} 0 obj\n{SignedHistory.Stream("6 0 << /Extra false >>", "/Type /ObjStm /N 2 /First 4").Replace("\\n", "\n", StringComparison.Ordinal)}\nendobj\n");
        var second = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"30 0 obj\n{SignedHistory.Stream("20 0 21 9999 << /D 1 >>", "/Type /ObjStm /N 2 /First 13").Replace("\\n", "\n", StringComparison.Ordinal)}\nendobj\n");
        var at = text.Length;
        var rows = new StringBuilder();
        void Row(int type, long field, int index) =>
            rows.Append((char)type).Append((char)(field >> 24 & 0xFF)).Append((char)(field >> 16 & 0xFF)).Append((char)(field >> 8 & 0xFF)).Append((char)(field & 0xFF))
                .Append((char)(index >> 8 & 0xFF)).Append((char)(index & 0xFF));
        Row(1, held + shift, 0);
        Row(2, 30, 0);
        Row(2, 30, 1);
        Row(1, second, 0);
        Row(1, at, 0);
        text.Append(CultureInfo.InvariantCulture,
            $"31 0 obj\n<< /Type /XRef /Size 32 /Root 1 0 R /Prev {previous} /W [1 4 2] /Index [{holder} 1 20 2 30 2] /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\nstartxref\n{at}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    /// <summary>
    /// <paramref name="signed"/>, then an update indexed by an uncompressed cross-reference stream, 31: object stream
    /// <paramref name="holder"/> defined again holding 6 and 20, its header ending before the third object its /N declares,
    /// and 20's row naming it; with <paramref name="lying"/>, a stream, 21, whose /Length lies too; with
    /// <paramref name="unproduced"/>, a row placing 21 third in the stream, which its header does not list.
    /// </summary>
    private static byte[] MemberUpdate(byte[] signed, int holder, bool lying = false, bool unproduced = false)
    {
        var text = new StringBuilder(Encoding.Latin1.GetString(signed));
        var previous = text.ToString()[(text.ToString().LastIndexOf("startxref", StringComparison.Ordinal) + "startxref".Length)..].Trim();
        previous = previous[..previous.IndexOfAny(['\r', '\n'])];
        var held = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"{holder} 0 obj\n{SignedHistory.Stream("6 0 20 19 << /Extra false >> << /New 1 >>", "/Type /ObjStm /N 3 /First 10").Replace("\\n", "\n", StringComparison.Ordinal)}\nendobj\n");
        var stream = text.Length;

        var catalog = text.Length;

        if (lying)
        {
            text.Append("21 0 obj\n<< /Length 3 >>\nstream\nabcdefgh\nendstream\nendobj\n");
            var root = System.Text.RegularExpressions.Regex.Match(Encoding.Latin1.GetString(signed), @"(?s)\n1 0 obj\s*<<(.*?)>>\s*endobj").Groups[1].Value;
            catalog = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"1 0 obj\n<<{root} /Extra 21 0 R >>\nendobj\n");
        }

        var at = text.Length;
        var rows = new StringBuilder();
        void Row(int type, long field, int index) =>
            rows.Append((char)type).Append((char)(field >> 24 & 0xFF)).Append((char)(field >> 16 & 0xFF)).Append((char)(field >> 8 & 0xFF)).Append((char)(field & 0xFF))
                .Append((char)(index >> 8 & 0xFF)).Append((char)(index & 0xFF));
        if (lying)
        {
            Row(1, catalog, 0);
        }

        Row(1, held, 0);
        Row(2, holder, 1);

        if (lying)
        {
            Row(1, stream, 0);
        }
        else if (unproduced)
        {
            Row(2, holder, 2);
        }

        Row(1, at, 0);
        text.Append(CultureInfo.InvariantCulture,
            $"31 0 obj\n<< /Type /XRef /Size 32 /Root 1 0 R /Prev {previous} /W [1 4 2] /Index [{(lying ? "1 1 " : string.Empty)}{holder} 1 20 {(lying || unproduced ? 2 : 1)} 31 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\nstartxref\n{at}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    [Fact]
    public void A_rewritten_index_after_a_signed_revision_indexed_by_a_stream_keeps_it_when_the_update_s_startxref_lies()
    {
        // The rebuilt history knows where the signed revision's stream ends, so the signature still covers a whole revision.
        var built = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).WithObject(6, "<< /Extra true >>").BuildWithXRefStream(1, compressedObjects: [6]);
        var input = Damage.StartXRefWrong(SignedHistory.Update(SignedFiles.Cover(built, built.Length), "9: << /Producer (Update) >>", trailer: string.Empty));

        var (report, repaired) = Repair(input, out _);
        using var disposal = repaired;

        report.Revision.Should().Be(1, "the section appended names the signed revision as its /Prev");
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void A_rewritten_index_after_a_signed_revision_indexed_by_a_table_is_a_stream_where_it_places_an_object_in_an_object_stream()
    {
        // The update after the signed revision writes object 11 in object stream 10, which only a cross-reference stream says.
        var update = SignedHistory.Update(SignedHistory.Signed(), $"10: {SignedHistory.Stream("11 0 << /Extra true >>", "/Type /ObjStm /N 1 /First 5")}");
        var input = Damage.StartXRefWrong(update);

        var (report, repaired) = Repair(input, out _);
        using var disposal = repaired;

        report.Revision.Should().Be(1);
        var appended = repaired.GetRevisions(cancellationToken: Token).Revisions[^1];
        appended.Sections.Should().ContainSingle().Which.Kind.Should().Be(PdfXRefSectionKind.Stream);
        ListedByStream(appended.Trailer!).Should().Contain([10, 11]).And.NotContain([1, 2, 3, 4, 5, 6, 7, 8, 9]);
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void A_rewritten_index_after_a_signed_revision_in_a_table_is_a_table()
    {
        var input = Damage.StartXRefWrong(SignedThenUpdated());

        var (_, repaired) = Repair(input, out _);
        using var disposal = repaired;

        repaired.GetRevisions(cancellationToken: Token).Revisions[^1].Sections.Should().ContainSingle().Which.Kind.Should().Be(PdfXRefSectionKind.Table);
    }

    [Fact]
    public void A_rewritten_index_lists_every_object_after_a_signed_revision_whose_own_index_must_be_rebuilt()
    {
        // The signed revision's table places its catalog where object 8 lies: its view, read from its section, is rebuilt to
        // find the catalog, and gives no index to leave rows to.
        var signed = SignedHistory.Signed();
        var text = Encoding.Latin1.GetString(signed);
        var row = text.IndexOf("0000000000 65535 f", StringComparison.Ordinal) + 20;
        signed = Encoding.Latin1.GetBytes(text[..row] + text.IndexOf("8 0 obj", StringComparison.Ordinal).ToString("D10", CultureInfo.InvariantCulture) + text[(row + 10)..]);
        var input = Damage.StartXRefWrong(SignedThenUpdated(signed));
        using (var document = new PdfReader().Open(input))
        {
            var signedRevision = document.GetRevisions(cancellationToken: Token).Revisions[0];
            using var view = document.OpenRevision(signedRevision.End!.Value, signedRevision.StartXRef!.Value, default);
            view.WasRepaired.Should().BeTrue("the signed revision's catalog is found only by rebuilding its index");
        }

        var (report, repaired) = Repair(input, out var written);
        using var disposal = repaired;

        report.Revision.Should().Be(1);
        AppendedRows(written, input.Length).Keys.Should().Contain([1, 2, 3, 4, 5, 6, 7, 8, 9], "the section lists every object the index holds");
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void A_revision_whose_end_is_unknown_is_never_the_signed_one()
    {
        // A range that covers nothing ends at offset 0 (#804): the update, cut before its %%EOF, has no end to place it at.
        var input = SignedThenUpdated(SignedFiles.Patch(SignedHistory.Signed(), 0, 0, 0, 0))[..^"%%EOF\n".Length];
        using var document = new PdfReader().Open(input);

        var plan = Conservative.Analyze(document, cancellationToken: Token);

        document.GetRevisions(cancellationToken: Token).Revisions[^1].End.Should().BeNull("the update's %%EOF is cut");
        plan.SignedRevision.Should().BeNull("no revision ends where the range does");
    }

    [Theory]
    [InlineData("shifted")]
    [InlineData("generation")]
    public void A_row_of_the_signed_revision_the_reader_corrects_is_listed_again_where_the_object_lies(string fault)
    {
        // The catalog's row a byte off, which the view, reading the catalog as it opens, corrects; or the font's row under
        // generation 1, its header's being 0: a reader that follows the row reads no object, and the section lists it.
        var signed = SignedHistory.Signed();
        var text = Encoding.Latin1.GetString(signed);
        var number = fault == "shifted" ? 1 : 8;
        var row = text.IndexOf("0000000000 65535 f", StringComparison.Ordinal) + (20 * number);
        var at = text.IndexOf($"\n{number} 0 obj", StringComparison.Ordinal) + 1;
        var written = fault == "shifted"
            ? string.Concat((at + 1).ToString("D10", CultureInfo.InvariantCulture), text.AsSpan(row + 10, 6))
            : at.ToString("D10", CultureInfo.InvariantCulture) + " 00001";
        var input = Damage.StartXRefWrong(SignedThenUpdated(Encoding.Latin1.GetBytes(text[..row] + written + text[(row + 16)..])));

        var (report, repaired) = Repair(input, out var bytes);
        using var disposal = repaired;

        report.Revision.Should().Be(1);
        AppendedRows(bytes, input.Length)[number].Should().Be((at, 0, 'n'));
        CoversItsRevision(repaired, 0);
    }

    /// <summary>
    /// Updates after a signed revision indexed by a stream, its object 6 the first of object stream 7, that place object 6
    /// elsewhere in an object stream: the first of another, the second of 7 written again; or after a signed revision whose
    /// table gives object 6 offset 0, the first of an object stream.
    /// </summary>
    public static TheoryData<string> ObjectStreamMoves => ["other stream", "other index", "row at 0"];

    [Theory]
    [MemberData(nameof(ObjectStreamMoves))]
    public void An_object_an_update_moves_in_an_object_stream_is_listed_after_the_signed_revision(string move)
    {
        byte[] signed;

        if (move == "row at 0")
        {
            var text = Encoding.Latin1.GetString(SignedHistory.Signed());
            var row = text.IndexOf("0000000000 65535 f", StringComparison.Ordinal) + (20 * 6);
            signed = Encoding.Latin1.GetBytes(text[..row] + "0000000000" + text[(row + 10)..]);
        }
        else
        {
            var built = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).WithObject(6, "<< /Extra true >>").BuildWithXRefStream(1, compressedObjects: [6]);
            signed = SignedFiles.Cover(built, built.Length);
        }

        var input = move == "other index"
            ? StreamUpdate(signed, 7, [(9, "<< /Producer (Update) >>"), (6, "<< /Extra false >>")])
            : StreamUpdate(signed, 10, [(6, "<< /Extra false >>")]);

        var (report, repaired) = Repair(input, out _);
        using var disposal = repaired;

        report.Revision.Should().Be(1);
        var appended = repaired.GetRevisions(cancellationToken: Token).Revisions[^1];
        ListedByStream(appended.Trailer!).Should().Contain(6, "the update places object 6 elsewhere than the signed revision does");
        CoversItsRevision(repaired, 0);
    }

    [Fact]
    public void A_rewritten_index_after_a_signed_revision_indexed_by_a_stream_whose_own_index_must_be_rebuilt_lists_every_object()
    {
        // The signed revision's stream places its catalog where the stream itself, object 8, lies, and the update writes the
        // catalog again: the signed revision's view is rebuilt, its object stream's members taken in as the document's are,
        // and the section lists them all the same.
        var built = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).WithObject(6, "<< /Extra true >>").BuildWithXRefStream(1, compressedObjects: [6]);
        var text = Encoding.Latin1.GetString(built);
        var rows = text.IndexOf("stream\n", text.IndexOf("/Type /XRef", StringComparison.Ordinal), StringComparison.Ordinal) + "stream\n".Length;
        var crossReference = text.IndexOf("8 0 obj", StringComparison.Ordinal);
        built[rows + 7 + 3] = (byte)(crossReference >> 8);
        built[rows + 7 + 4] = (byte)crossReference;
        var input = SizeWritten(
            SignedHistory.Update(SignedFiles.Cover(built, built.Length), "1: << /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>", trailer: string.Empty),
            900);

        var (report, repaired) = Repair(input, out _);
        using var disposal = repaired;

        report.Revision.Should().Be(1);
        ListedByStream(repaired.GetRevisions(cancellationToken: Token).Revisions[^1].Trailer!).Should().Contain([1, 2, 3, 4, 5, 6]);
        CoversItsRevision(repaired, 0);
    }

    private static (PdfRepairReport Report, PdfDocument Repaired) Repair(byte[] input) => Repair(input, out _);

    private static (PdfRepairReport Report, PdfDocument Repaired) Repair(byte[] input, out byte[] bytes)
    {
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();
        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);
        bytes = output.ToArray();
        bytes.AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue("a conservative repair keeps every byte the file had");
        var repaired = new PdfReader().Open(bytes);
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

    /// <summary>The rows of the classic table appended past <paramref name="length"/>: each number's offset or next, generation and type.</summary>
    private static Dictionary<int, (long Field, int Generation, char Type)> AppendedRows(byte[] bytes, int length)
    {
        var text = Encoding.Latin1.GetString(bytes, length, bytes.Length - length);
        var lines = text[(text.IndexOf("xref\n", StringComparison.Ordinal) + "xref\n".Length)..text.IndexOf("trailer", StringComparison.Ordinal)]
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var rows = new Dictionary<int, (long, int, char)>();

        for (var i = 0; i < lines.Length;)
        {
            var header = lines[i++].Split(' ');
            var first = int.Parse(header[0], CultureInfo.InvariantCulture);

            for (var k = 0; k < int.Parse(header[1], CultureInfo.InvariantCulture); k++, i++)
            {
                rows[first + k] = (long.Parse(lines[i][..10], CultureInfo.InvariantCulture), int.Parse(lines[i][11..16], CultureInfo.InvariantCulture), lines[i][17]);
            }
        }

        return rows;
    }

    /// <summary>
    /// Appends an update indexed by a cross-reference stream whose <c>/Size</c>, 900, lies: object stream
    /// <paramref name="holder"/> holding <paramref name="packed"/> in order, a row for each.
    /// </summary>
    private static byte[] StreamUpdate(byte[] original, int holder, (int Number, string Body)[] packed, int size = 900)
    {
        var text = new StringBuilder(Encoding.Latin1.GetString(original));
        var tail = text.ToString();
        var previous = tail[(tail.LastIndexOf("startxref", StringComparison.Ordinal) + "startxref".Length)..].Trim().Split('\n')[0];
        var header = new StringBuilder();
        var contents = new StringBuilder();
        var rows = new SortedDictionary<int, (int Type, long Field, int Index)>();

        for (var index = 0; index < packed.Length; index++)
        {
            header.Append(CultureInfo.InvariantCulture, $"{packed[index].Number} {contents.Length} ");
            contents.Append(packed[index].Body).Append('\n');
            rows[packed[index].Number] = (2, holder, index);
        }

        rows[holder] = (1, text.Length, 0);
        text.Append(CultureInfo.InvariantCulture, $"{holder} 0 obj\n<< /Type /ObjStm /N {packed.Length} /First {header.Length} /Length {header.Length + contents.Length} >>\nstream\n{header}{contents}\nendstream\nendobj\n");
        const int Self = 20;
        var at = text.Length;
        rows[Self] = (1, at, 0);
        var data = new StringBuilder();
        var listed = new StringBuilder();

        foreach (var (number, (type, field, inStream)) in rows)
        {
            listed.Append(CultureInfo.InvariantCulture, $"{number} 1 ");
            data.Append((char)type).Append((char)(field >> 24 & 0xFF)).Append((char)(field >> 16 & 0xFF)).Append((char)(field >> 8 & 0xFF)).Append((char)(field & 0xFF))
                .Append((char)(inStream >> 8 & 0xFF)).Append((char)(inStream & 0xFF));
        }

        text.Append(CultureInfo.InvariantCulture, $"{Self} 0 obj\n<< /Type /XRef /Size {size} /W [1 4 2] /Index [{listed.ToString().TrimEnd()}] /Root 1 0 R /Prev {previous} /Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\nstartxref\n{at}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    /// <summary>The numbers a cross-reference stream's <c>/Index</c> lists, or 0 to its <c>/Size</c> without one.</summary>
    private static List<int> ListedByStream(Objects.PdfDictionary trailer)
    {
        var numbers = new List<int>();
        var index = trailer.TryGetValue(Objects.PdfName.Get("Index"), out var value) ? value as Objects.PdfArray : null;

        for (var i = 0; index is not null && i < index.Count; i += 2)
        {
            var first = (int)((Objects.PdfInteger)index[i]).Value;
            numbers.AddRange(Enumerable.Range(first, (int)((Objects.PdfInteger)index[i + 1]).Value));
        }

        return numbers;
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

    /// <summary>The file with every in-use entry of its first table moved by <paramref name="delta"/> bytes, written in place.</summary>
    private static byte[] RowsShifted(byte[] bytes, int delta)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var free = text.IndexOf("0000000000 65535 f", text.IndexOf("\nxref", StringComparison.Ordinal), StringComparison.Ordinal);
        var length = text.IndexOf('\n', free) + 1 - free;
        var builder = new StringBuilder(text);

        for (var row = free + length; text[row + 17] is 'n' or 'f'; row += length)
        {
            if (text[row + 17] == 'n')
            {
                var offset = long.Parse(text.AsSpan(row, 10), CultureInfo.InvariantCulture) + delta;
                builder.Remove(row, 10).Insert(row, offset.ToString("D10", CultureInfo.InvariantCulture));
            }
        }

        return Encoding.Latin1.GetBytes(builder.ToString());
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

    /// <summary>The file with the entry its last table gives object 6, the update's text field, a byte further, written in place.</summary>
    private static byte[] UpdatedEntryShifted(byte[] bytes)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var row = text.IndexOf("\n6 1\n", text.LastIndexOf("\nxref", StringComparison.Ordinal), StringComparison.Ordinal) + "\n6 1\n".Length;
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
