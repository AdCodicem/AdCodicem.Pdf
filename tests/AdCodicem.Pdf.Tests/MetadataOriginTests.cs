using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The metadata changes that stand alone after a certification once what an earlier revision wrote them beside is taken out
/// (#1488): allowed where they stood beside it when written, never where a revision changed the metadata alone.
/// </summary>
public class MetadataOriginTests
{
    private const string Comment = "28: << /Type /Annot /Subtype /Text /Rect [500 700 520 720] >>";
    private const string Info = "9: << /Producer (Edited) >>";
    private const string OtherInfo = "9: << /Producer (Edited again) >>";

    private static readonly string Commented = $"3: {SignedHistory.Page("[4 0 R 6 0 R 28 0 R]")}\n{Comment}";
    private static readonly string Uncommented = $"3: {SignedHistory.Page()}";
    private static readonly string Packet = SignedHistory.Stream("<x:xmpmeta xmlns:x='adobe:ns:meta/'/>", "/Type /Metadata /Subtype /XML");
    private static readonly PdfSaveOptions Update = new() { Mode = PdfSaveMode.Incremental };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Each revision after the certification, <c>-</c> before one that frees the comment.</summary>
    public static TheoryData<string, string, string[], bool> Histories => new()
    {
        { "written with the comment", "3", [$"{Commented}\n{Info}", "-" + Uncommented], true },
        { "written while the comment stood", "3", [Commented, Info, "-" + Uncommented], true },
        { "written with the comment's removal", "3", [Commented, $"-{Uncommented}\n{Info}"], true },
        { "written with the comment, then with its removal", "3", [$"{Commented}\n{Info}", $"-{Uncommented}\n{OtherInfo}"], true },
        { "written with the comment, two revisions back", "3", [$"{Commented}\n{Info}", "-" + Uncommented, "40: (orphan)"], true },
        { "written alone", "3", [Info], false },
        { "written alone, then an orphan", "3", [Info, "40: (orphan)"], false },
        { "written before the comment", "3", [Info, Commented, "-" + Uncommented], false },
        { "written after the comment went", "3", [Commented, "-" + Uncommented, Info], false },
        { "written again after the comment went", "3", [$"{Commented}\n{Info}", "-" + Uncommented, OtherInfo], false },
        { "written beside a comment the certification forbids", "2", [$"{Commented}\n{Info}", "-" + Uncommented], false },
        { "written beside a version raised", "3", [$"1: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /Version /2.0")}\n{Info}", $"1: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> ")}"], false },
    };

    [Theory]
    [MemberData(nameof(Histories))]
    public void Metadata_left_alone_is_judged_by_what_stood_beside_it_when_written(string history, string docMdp, string[] revisions, bool isAllowed)
    {
        var bytes = Build(docMdp, revisions);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(isAllowed ? PdfChangeVerdict.AllowedChanges : PdfChangeVerdict.ForbiddenChanges, history);
        changes.Changes.Single(change => change.Class == PdfChangeClass.Metadata).BrokenPermission
            .Should().Be(isAllowed ? null : PdfSignaturePermissionKind.DocMdp);
    }

    [Fact]
    public void Metadata_a_later_section_gives_back_to_an_earlier_revisions_bytes_is_that_sections_change()
    {
        // The comment and its metadata, both taken back, then a section alone that names the metadata's bytes again.
        var first = Build("3", $"{Commented}\n{Info}");
        var place = Encoding.Latin1.GetString(first).LastIndexOf("9 0 obj", StringComparison.Ordinal);
        var second = SignedHistory.Update(first, $"{Uncommented}\n9: << /Producer (First) >>", freed: [28]);
        var given = Encoding.Latin1.GetString(second);
        var previous = given.LastIndexOf("xref\n", given.LastIndexOf("startxref", StringComparison.Ordinal) - 1, StringComparison.Ordinal);
        var bytes = Encoding.Latin1.GetBytes(
            $"{given}xref\n9 1\n{place:D10} 00000 n \ntrailer\n<< /Size 41 /Root 1 0 R /Prev {previous} /Info 9 0 R >>\nstartxref\n{given.Length}\n%%EOF\n");

        var changes = Classify(bytes);

        changes.Changes.Should().ContainSingle(change => change.Id.Number == 9).Which.BrokenPermission.Should().Be(PdfSignaturePermissionKind.DocMdp);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Forged")]
    [InlineData("Edited")]
    public void Metadata_an_object_stream_holds_was_written_by_the_revision_that_wrote_the_stream(string? rewritten)
    {
        // Object stream 20 holds the metadata: written again once the comment is gone, no row names the metadata itself.
        var signed = SignedHistory.Signed("3");
        var commented = Compressed(SignedHistory.Update(signed, Commented), "<< /Producer (Edited) >>", namesMember: true);
        var bytes = SignedHistory.Update(commented, Uncommented, freed: [28]);

        if (rewritten is not null)
        {
            bytes = Compressed(bytes, $"<< /Producer ({rewritten}) >>", namesMember: false);
        }

        var changes = Classify(bytes);

        changes.Changes.Should().ContainSingle(change => change.Id.Number == 9).Which.Should().BeEquivalentTo(
            new { Class = PdfChangeClass.Metadata, BrokenPermission = rewritten is not null ? PdfSignaturePermissionKind.DocMdp : (PdfSignaturePermissionKind?)null });
    }

    [Fact]
    public void Metadata_a_later_trailer_names_again_is_that_trailers_change()
    {
        // The information written beside the comment, named no more as the comment goes, then named again by a trailer alone.
        var first = SignedHistory.Update(SignedHistory.Signed("3"), $"{Commented}\n33: << /Producer (Forged) >>", trailer: "/Info 33 0 R");
        var second = SignedHistory.Update(first, Uncommented, freed: [28]);
        var bytes = SignedHistory.Update(second, "40: (orphan)", trailer: "/Info 33 0 R");

        Classify(bytes).Changes.Should().ContainSingle(change => change.Id.Number == 33).Which.BrokenPermission.Should().Be(PdfSignaturePermissionKind.DocMdp);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Metadata_a_revision_between_names_no_more_out_of_its_newest_trailer_is_the_change_of_the_one_that_names_it_again(bool isHybrid)
    {
        // The comment goes in a revision whose newest trailer names no information: an older section of it does, or its table's stream.
        var first = Encoding.Latin1.GetString(SignedHistory.Update(SignedHistory.Signed("3"), $"{Commented}\n33: << /Producer (Forged) >>", trailer: "/Info 33 0 R"));
        var previous = StartXRef(first);
        string second;

        if (isHybrid)
        {
            second = Hybrid(first, Uncommented, "/Info 9 0 R");
        }
        else
        {
            // A section written past the newer one that names it is the same save's.
            second = Encoding.Latin1.GetString(SignedHistory.Update(Encoding.Latin1.GetBytes(first), Uncommented, freed: [28], trailer: string.Empty));
            var end = second.LastIndexOf("startxref", StringComparison.Ordinal);
            var at = second.LastIndexOf($"/Prev {previous}", StringComparison.Ordinal);
            second = $"{second[..at]}/Prev {end}{second[(at + "/Prev ".Length + previous.Length)..end]}xref\n0 0\ntrailer\n<< /Size 46 /Root 1 0 R /Info 9 0 R /Prev {previous} >>\n{second[end..]}";
        }

        var bytes = Encoding.Latin1.GetBytes(second);
        Revisions(bytes).Should().Be(3);
        ProducerOf(bytes).Should().Be("First");
        bytes = SignedHistory.Update(bytes, "40: (orphan)", trailer: "/Info 33 0 R");
        ProducerOf(bytes).Should().Be("Forged");

        Classify(bytes).Changes.Should().ContainSingle(change => change.Id.Number == 33).Which.BrokenPermission.Should().Be(PdfSignaturePermissionKind.DocMdp);

        static string ProducerOf(byte[] bytes)
        {
            using var document = new PdfReader().Open(bytes, cancellationToken: Token);
            document.GetRevisions(cancellationToken: Token).IsReliable.Should().BeTrue();
            return Encoding.Latin1.GetString(document.Info!.Get(PdfName.Get("Producer")).Should().BeOfType<PdfString>().Subject.Bytes.Span);
        }
    }

    [Fact]
    public void Metadata_of_a_catalog_a_later_trailer_names_again_is_that_trailers_change()
    {
        var catalog = SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /Metadata 50 0 R");
        var first = SignedHistory.Update(SignedHistory.Signed("3"), $"{Commented}\n60: {catalog}\n50: {Packet}", root: "60 0 R");

        Classify(SignedHistory.Update(first, Uncommented, freed: [28], root: "60 0 R")).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
        var left = SignedHistory.Update(first, Uncommented, freed: [28]);
        Classify(SignedHistory.Update(left, "40: (orphan)", root: "60 0 R")).Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges);
    }

    [Fact]
    public void Each_part_of_the_metadata_compared_with_what_it_was_is_a_check_of_the_token()
    {
        // The parts are classified in the newest revision and in the one that wrote them, then compared: seven checks a part, one of them the
        // comparison's.
        (Checks(300) - Checks(100)).Should().BeGreaterThanOrEqualTo(7 * 200);

        static long Checks(int parts)
        {
            var numbers = Enumerable.Range(100, parts);
            var information = $"9: << /Producer (Edited) /Parts [{string.Join(' ', numbers.Select(static number => $"{number} 0 R"))}] >>\n{string.Join('\n', numbers.Select(static number => $"{number}: ({number})"))}";
            using var document = (PdfDocument)new PdfReader().Open(Build("3", $"{Commented}\n{information}", "-" + Uncommented), cancellationToken: Token);
            var monitor = new OperationMonitor(null, Token);
            var changes = document.ClassifyChangesUnder(document.GetSignatures(cancellationToken: Token).Single(), ref monitor);
            changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
            changes.Changes.Count(static change => change.Class == PdfChangeClass.Metadata).Should().Be(parts + 1);
            return monitor.Checks;
        }
    }

    [Fact]
    public void Metadata_a_later_trailer_names_beside_metadata_written_with_the_comment_is_not_excused()
    {
        // The catalog's stream was metadata when written, object 33 was not: one of the two is not enough.
        var catalog = SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /Metadata 50 0 R");
        var first = SignedHistory.Update(SignedHistory.Signed("3"), $"{Commented}\n1: {catalog}\n50: {Packet}\n33: << /Producer (Hidden) >>");
        var kept = SignedHistory.Update(first, Uncommented, freed: [28]);
        var named = SignedHistory.Update(first, Uncommented, freed: [28], trailer: "/Info 33 0 R");

        Classify(kept).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
        Classify(named).Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges);
    }

    [Fact]
    public void A_stream_the_catalog_names_only_once_the_comment_is_gone_is_not_excused()
    {
        // The signed catalog names stream 50, which no revision defines yet; the comment's names none, and defines it.
        const string Perms = "/Perms << /DocMDP 5 0 R >> ";
        var signed = SignedHistory.Signed("3", catalogEntries: "/Metadata 50 0 R");
        var first = SignedHistory.Update(signed, $"{Commented}\n1: {SignedHistory.Catalog(entries: Perms)}\n50: {Packet}");
        var bytes = SignedHistory.Update(first, $"{Uncommented}\n1: {SignedHistory.Catalog(entries: Perms + "/Metadata 50 0 R")}", freed: [28]);

        Classify(bytes).Changes.Should().ContainSingle(change => change.Id.Number == 50).Which.Should().BeEquivalentTo(
            new { Class = PdfChangeClass.Metadata, BrokenPermission = (PdfSignaturePermissionKind?)PdfSignaturePermissionKind.DocMdp });
    }

    [Fact]
    public void A_trailer_that_leaves_the_information_out_changes_nothing()
    {
        var catalog = SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /Metadata 50 0 R");
        var first = SignedHistory.Update(SignedHistory.Signed("3"), $"{Commented}\n1: {catalog}\n50: {Packet}", trailer: string.Empty);

        Classify(SignedHistory.Update(first, Uncommented, freed: [28], trailer: string.Empty)).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
        Classify(SignedHistory.Update(first, Uncommented, freed: [28])).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
    }

    [Theory]
    [InlineData("42: 4", true)]
    [InlineData("42: 40", false)]
    public void Metadata_that_reads_otherwise_since_through_what_its_object_stream_refers_to_is_not_excused(string later, bool isAllowed)
    {
        // The object stream says through object 42 where its member starts: a later revision that writes 42 alone changes it.
        const string Held = "<< /Producer (Edited) >>            << /Producer (Forged) >>";
        var first = SignedHistory.Update(SignedHistory.Signed("3"), Commented + "\n42: 4");
        var second = Compressed(first, Held, namesMember: true, start: "42 0 R");
        var third = SignedHistory.Update(second, Uncommented, freed: [28]);
        var bytes = SignedHistory.Update(third, later);
        using var document = new PdfReader().Open(bytes, cancellationToken: Token);
        document.Info!.Get(PdfName.Get("Producer")).Should().BeOfType<PdfString>().Which.Bytes.ToArray().Should().Equal(isAllowed ? "Edited"u8.ToArray() : "Forged"u8.ToArray());

        Classify(bytes).Verdict.Should().Be(isAllowed ? PdfChangeVerdict.AllowedChanges : PdfChangeVerdict.ForbiddenChanges);
    }

    [Fact]
    public void Metadata_written_by_a_revision_whose_end_is_unknown_is_not_excused()
    {
        var signed = SignedHistory.Signed("3");
        var text = Encoding.Latin1.GetString(Build("3", $"{Commented}\n{Info}", "-" + Uncommented));
        var keyword = text.IndexOf("startxref", signed.Length, StringComparison.Ordinal);
        var bytes = Encoding.Latin1.GetBytes(text.Remove(keyword, 9).Insert(keyword, "garbage()"));
        using var document = new PdfReader().Open(bytes, cancellationToken: Token);
        var history = document.GetRevisions(cancellationToken: Token);
        history.IsReliable.Should().BeTrue();
        history.Revisions[1].End.Should().BeNull();

        Classify(bytes).Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges);
    }

    [Fact]
    public void An_earlier_revisions_stream_a_validations_bound_leaves_undecoded_leaves_the_signature_not_judged()
    {
        // The content is written again under its filter beside the comment, then given back with it: only the revision between
        // compares it by decoding, past what the validation may still decode (#740).
        const string Content = "425420285369676E6564207465787429205466204554>";
        const string Filter = "/Filter /ASCIIHexDecode";
        var signed = SignedHistory.Signed("3", extraObjects: $"7: {SignedHistory.Stream(Content, Filter)}");
        var first = SignedHistory.Update(signed, $"{Commented}\n{Info}\n7: {SignedHistory.Stream("42 54" + Content[4..], Filter)}");
        var bytes = SignedHistory.Update(first, $"{Uncommented}\n7: {SignedHistory.Stream(Content, Filter)}", freed: [28]);

        Rules(1).Should().Contain(PdfValidationRuleId.SignatureCheckedInPart).And.NotContain(PdfValidationRuleId.SignatureForbiddenChange);
        Rules(1_000_000).Should().NotContain([PdfValidationRuleId.SignatureCheckedInPart, PdfValidationRuleId.SignatureForbiddenChange]);

        List<PdfValidationRuleId> Rules(int bound)
        {
            using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = bound } }).Open(bytes, cancellationToken: Token);
            return [.. new PdfValidator().Validate(document, cancellationToken: Token).Findings.Select(finding => finding.RuleId)];
        }
    }

    [Fact]
    public void Metadata_no_section_is_known_to_have_written_is_not_excused()
    {
        using var document = (PdfDocument)new PdfReader().Open(Build("3", $"{Commented}\n{Info}", "-" + Uncommented), cancellationToken: Token);
        var signature = document.GetSignatures(cancellationToken: Token).Single();
        var history = (PdfRevisionHistory)document.GetRevisions(cancellationToken: Token);
        using var older = history.Revisions[0].Open();
        var origin = new MetadataOrigin(document, history, ofUpdate: false);
        var monitor = default(OperationMonitor);

        origin.WasAccompanied(signature, older, document, [9], ref monitor).Should().BeTrue();
        origin.WasAccompanied(signature, older, document, [900], ref monitor).Should().BeFalse();
    }

    [Fact]
    public void A_guard_the_revision_that_wrote_the_metadata_reaches_is_reported_and_the_classification_not_kept()
    {
        // The comment weighs more than an object may: the revision that wrote it alone reads it, the page listing it all the same.
        var heavy = Commented.Replace("/Subtype /Text", $"/Subtype /Text /Contents ({new string('x', 5_000)})", StringComparison.Ordinal);
        var bytes = Build("3", $"{heavy}\n{Info}", "-" + Uncommented);
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 4_000 } }).Open(bytes, cancellationToken: Token);
        var signature = document.GetSignatures(cancellationToken: Token).Single();

        var changes = document.ClassifyChanges(signature, cancellationToken: Token);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
        document.Diagnostics.Should().Contain(report => report.Code == PdfDiagnosticCode.LimitObject);
        document.ClassifyChanges(signature, cancellationToken: Token).Should().NotBeSameAs(changes);
    }

    [Fact]
    public void Metadata_a_later_trailer_alone_names_was_none_when_written()
    {
        // The object is written beside the comment, nothing naming it: the last trailer alone makes it the information.
        var first = SignedHistory.Update(SignedHistory.Signed("3"), $"{Commented}\n33: << /Producer (Hidden) >>");
        var bytes = SignedHistory.Update(first, Uncommented, freed: [28], trailer: "/Info 33 0 R");

        var changes = Classify(bytes);

        changes.Changes.Single(change => change.Id.Number == 33).Should().BeEquivalentTo(
            new { Class = PdfChangeClass.Metadata, BrokenPermission = (PdfSignaturePermissionKind?)PdfSignaturePermissionKind.DocMdp });
    }

    [Fact]
    public void Taking_out_the_last_comment_is_saved_whoever_wrote_the_metadata_with_it()
    {
        using var document = (PdfDocument)new PdfReader().Open(Build("3", $"{Commented}\n{Info}"), cancellationToken: Token);
        new PdfAnnotator().Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        Save(document).Should().Be(PdfChangeVerdict.AllowedChanges);
    }

    [Fact]
    public void The_corpus_comment_of_a_certified_contract_is_taken_out_and_the_certification_kept()
    {
        using var document = (PdfDocument)new PdfReader().Open(Corpus.PathOf("documents/signed/pyhanko-contract-certified-p3-annotated.pdf"), cancellationToken: Token);
        new PdfAnnotator().Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        Save(document).Should().Be(PdfChangeVerdict.AllowedChanges);
    }

    [Fact]
    public void Metadata_the_update_writes_beside_the_last_comments_removal_is_saved()
    {
        using var document = (PdfDocument)new PdfReader().Open(Build("3", Commented), cancellationToken: Token);
        new PdfAnnotator().Remove(document, PdfAnnotationFilter.Default).Should().Be(1);
        SetProducer(document);

        Save(document).Should().Be(PdfChangeVerdict.AllowedChanges);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Metadata_the_update_changes_alone_is_refused_whatever_came_and_went_before(bool writtenBefore)
    {
        using var document = (PdfDocument)new PdfReader().Open(Build("3", writtenBefore ? $"{Commented}\n{Info}" : Commented, "-" + Uncommented), cancellationToken: Token);
        SetProducer(document);
        var output = new MemoryStream();

        FluentActions.Invoking(() => document.Save(output, Update, cancellationToken: Token))
            .Should().Throw<PdfSignatureInvalidationException>().Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
        output.Length.Should().Be(0);
    }

    [Fact]
    public void The_information_the_update_takes_out_alone_is_refused_whatever_metadata_came_with_a_comment()
    {
        using var document = (PdfDocument)new PdfReader().Open(Build("3", $"{Commented}\n{Info}", "-" + Uncommented), cancellationToken: Token);
        document.RemoveInfo();

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update, cancellationToken: Token)).Should().Throw<PdfSignatureInvalidationException>();
    }

    [Fact]
    public void A_revision_that_rows_the_head_of_the_free_list_alone_wrote_no_metadata()
    {
        var first = Encoding.Latin1.GetString(Build("3", $"{Commented}\n{Info}", "-" + Uncommented));
        var bytes = Encoding.Latin1.GetBytes(
            $"{first}xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 41 /Root 1 0 R /Prev {StartXRef(first)} /Info 9 0 R >>\nstartxref\n{first.Length}\n%%EOF\n");

        Classify(bytes).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void A_hybrid_revision_that_names_no_information_is_trusted_for_what_it_writes_alone(bool writtenBefore, bool isAllowed)
    {
        var first = Encoding.Latin1.GetString(Build("3", writtenBefore ? $"{Commented}\n{Info}" : Commented));
        var bytes = Encoding.Latin1.GetBytes(Hybrid(first, writtenBefore ? Uncommented : $"{Uncommented}\n{Info}", string.Empty));

        Classify(bytes).Verdict.Should().Be(isAllowed ? PdfChangeVerdict.AllowedChanges : PdfChangeVerdict.ForbiddenChanges);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Metadata_excused_so_far_that_the_update_writes_again_alone_is_refused(bool isHybrid)
    {
        // Read as broken before the update, it would be no change the update makes.
        var first = Build("3", Commented);
        var written = $"{Uncommented}\n{Info}\n1: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /Metadata 50 0 R")}\n50: {Packet}";
        var bytes = isHybrid ? Encoding.Latin1.GetBytes(Hybrid(Encoding.Latin1.GetString(first), written, string.Empty)) : SignedHistory.Update(first, written, freed: [28]);
        Classify(bytes).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
        using var document = (PdfDocument)new PdfReader().Open(bytes, cancellationToken: Token);
        EditProducer(document);

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update, cancellationToken: Token)).Should().Throw<PdfSignatureInvalidationException>();
    }

    [Fact]
    public void Metadata_the_update_writes_first_beside_the_last_comments_removal_is_saved()
    {
        // The list of the page's annotations is an object after the metadata's: the update starts with the metadata.
        var signed = SignedHistory.Signed("3", extraObjects: $"50: {Packet}", catalogEntries: "/Metadata 50 0 R ");
        var bytes = SignedHistory.Update(signed, $"3: {SignedHistory.Page("60 0 R")}\n60: [4 0 R 6 0 R 28 0 R]\n{Comment}");
        using var document = (PdfDocument)new PdfReader().Open(bytes, cancellationToken: Token);
        document.SetObject(new PdfObjectId(60, 0), new PdfArray([document.ReferenceTo(new PdfObjectId(4, 0)), document.ReferenceTo(new PdfObjectId(6, 0))]));
        document.SetObject(new PdfObjectId(50, 0), new PdfStream(((PdfStream)document.GetObject(new PdfObjectId(50, 0))).Dictionary, PdfStreamData.FromMemory("<x:xmpmeta xmlns:x='adobe:ns:meta/'></x:xmpmeta>"u8.ToArray())));
        var output = new MemoryStream();

        document.Save(output, Update, cancellationToken: Token);

        Encoding.Latin1.GetString(output.ToArray())[bytes.Length..].Should().StartWith("50 0 obj");
        Classify(output.ToArray()).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
    }

    [Fact]
    public void Information_a_later_trailer_names_beside_metadata_excused_is_not_excused()
    {
        // The signed revision holds information nothing names: named by the last trailer, it is a change no object shows.
        var catalog = SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /Metadata 50 0 R");
        var signed = SignedHistory.Signed("3", extraObjects: "33: << /Producer (Forged) >>");
        var first = SignedHistory.Update(signed, $"{Commented}\n1: {catalog}\n50: {Packet}");
        Classify(SignedHistory.Update(first, Uncommented, freed: [28])).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);

        Classify(SignedHistory.Update(first, Uncommented, freed: [28], trailer: "/Info 33 0 R")).Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1_000_000, true)]
    public void Metadata_whose_data_ends_elsewhere_since_is_judged_by_what_it_decodes_to(int bound, bool isJudged)
    {
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = bound } }).Open(EndingElsewhere(), cancellationToken: Token);

        var rules = new PdfValidator().Validate(document, cancellationToken: Token).Findings.Select(finding => finding.RuleId).ToList();

        rules.Contains(PdfValidationRuleId.SignatureCheckedInPart).Should().Be(!isJudged);
        rules.Should().NotContain(PdfValidationRuleId.SignatureForbiddenChange);
    }

    [Fact]
    public void Metadata_a_guard_keeps_from_being_compared_is_not_excused_and_the_guard_is_reported()
    {
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxDecodedStreamLength = 30 } }).Open(EndingElsewhere(), cancellationToken: Token);

        var signature = document.GetSignatures(cancellationToken: Token).Single();

        var changes = document.ClassifyChanges(signature, cancellationToken: Token);

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges);
        document.Diagnostics.Should().Contain(report => report.Code == PdfDiagnosticCode.LimitDecodedStream);
        document.ClassifyChanges(signature, cancellationToken: Token).Should().NotBeSameAs(changes);
    }

    [Fact]
    public void Metadata_alone_without_a_certification_opens_no_revision_more()
    {
        var heavy = Commented.Replace("/Subtype /Text", $"/Subtype /Text /Contents ({new string('x', 5_000)})", StringComparison.Ordinal);
        var bytes = SignedHistory.Update(SignedHistory.Update(SignedHistory.Signed(), $"{heavy}\n{Info}"), Uncommented, freed: [28]);
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 4_000 } }).Open(bytes, cancellationToken: Token);

        document.ClassifyChanges(document.GetSignatures(cancellationToken: Token).Single(), cancellationToken: Token).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);

        document.Diagnostics.Should().NotContain(report => report.Code == PdfDiagnosticCode.LimitObject);
    }

    [Fact]
    public void A_guard_only_the_revision_that_wrote_the_metadata_reaches_is_reported()
    {
        // The annotation is as it was when signed, and listed by that revision alone: no comparison reads it.
        var heavy = Comment.Replace("/Subtype /Text", $"/Subtype /Text /Contents ({new string('x', 5_000)})", StringComparison.Ordinal);
        var bytes = SignedHistory.Update(
            SignedHistory.Update(SignedHistory.Signed("3", extraObjects: heavy), $"3: {SignedHistory.Page("[4 0 R 6 0 R 28 0 R]")}\n{Info}"), Uncommented);
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 4_000 } }).Open(bytes, cancellationToken: Token);

        _ = document.ClassifyChanges(document.GetSignatures(cancellationToken: Token).Single(), cancellationToken: Token);

        document.Diagnostics.Should().Contain(report => report.Code == PdfDiagnosticCode.LimitObject);
    }

    [Fact]
    public void What_the_signed_revision_itself_changed_accompanies_no_metadata_written_after_it()
    {
        // A revision before the signed one holds the comment. The signed one takes it out, and writes the information with no row, which its view finds as it
        // rebuilds its index, its catalog lying elsewhere than its row says; the last one, whose catalog is found, reads the information before.
        var catalog = SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> ");
        var first = Encoding.Latin1.GetString(SignedHistory.Signed("3", extraObjects: Comment, page: SignedHistory.Page("[4 0 R 6 0 R 28 0 R]")));
        first = first.Replace(SignedFiles.Head, "/Foo /Bar".PadRight(SignedFiles.Head.Length), StringComparison.Ordinal);
        var range = first.IndexOf("/ByteRange [", StringComparison.Ordinal);
        var length = "/ByteRange ".Length + SignedFiles.RangeSlot.Length;
        first = $"{first[..range]}{"/Nothing".PadRight(length)}{first[(range + length)..]}";
        var signature = SignedFiles.Dictionary(
            entries: "/Reference [<< /Type /SigRef /TransformMethod /DocMDP /TransformParams << /Type /TransformParams /P 3 /V /1.2 >> /Data 1 0 R >>]");
        var text = Encoding.Latin1.GetString(SignedHistory.Update(
            Encoding.Latin1.GetBytes(first), $"1: {catalog}\n{Uncommented}\n5: {signature}\n9: << /Producer (Second) >>", freed: [28]));
        text = PlacedAt(text, 1, 900);
        var row = text.LastIndexOf("\n9 1\n", StringComparison.Ordinal);
        text = text.Remove(row, "\n9 1\n".Length + 19);
        var signed = SignedFiles.Cover(Encoding.Latin1.GetBytes(text), text.Length);

        Classify(SignedHistory.Update(signed, $"1: {catalog}")).Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges);
    }

    [Fact]
    public void A_signed_revision_that_reads_otherwise_once_its_index_is_rebuilt_accompanies_no_metadata()
    {
        // Two definitions of the comment, the later with no row: the signed revision's view reads one, then the other once the row of object 35 has it rebuild its index.
        var later = Comment.Replace("500 700", "501 701", StringComparison.Ordinal);
        var text = Encoding.Latin1.GetString(SignedHistory.Signed("3", extraObjects: $"{Comment}\n35: (broken row)", page: SignedHistory.Page("[4 0 R 6 0 R 28 0 R]")));
        var table = text.LastIndexOf("\nxref\n", StringComparison.Ordinal) + 1;
        text = $"{text[..table]}28 0 obj\n{later[4..]}\nendobj\n%{new string('p', 1_500)}\n{text[table..]}";
        text = $"{text[..text.LastIndexOf("startxref", StringComparison.Ordinal)]}startxref\n{text.LastIndexOf("\nxref\n", StringComparison.Ordinal) + 1}\n%%EOF\n";
        text = PlacedAt(text, 35, 20);
        var signed = SignedFiles.Cover(Encoding.Latin1.GetBytes(text), text.Length);
        var bytes = SignedHistory.Update(signed, $"9: << /Producer (Edited) >>\n{later}\n35: (broken row)");
        using var document = (PdfDocument)new PdfReader().Open(bytes, cancellationToken: Token);
        document.SetObject(new PdfObjectId(40, 0), new PdfString("orphan"u8.ToArray()));

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update, cancellationToken: Token)).Should().Throw<PdfSignatureInvalidationException>();
    }

    [Fact]
    public void Looking_for_the_revision_that_wrote_an_object_leaves_the_readers_monitor_as_it_was()
    {
        using var document = (PdfDocument)new PdfReader().Open(Build("3", $"{Commented}\n{Info}"), cancellationToken: Token);
        var held = document.Reader.Monitor.Checks;
        var monitor = new OperationMonitor(Token);

        document.NewestRevisionNaming([9], ref monitor).Should().Be(1);

        monitor.Checks.Should().BePositive();
        document.Reader.Monitor.Checks.Should().Be(held);
    }

    [Fact]
    public void Cancelling_at_any_check_of_the_earlier_revisions_reading_cancels_the_classification()
    {
        var bytes = Build("3", $"{Commented}\n{Info}", "-" + Uncommented);
        using var document = (PdfDocument)new PdfReader().Open(bytes, cancellationToken: Token);
        var signature = document.GetSignatures(cancellationToken: Token).Single();
        var whole = new OperationMonitor(null, Token);
        document.ClassifyChangesUnder(signature, ref whole).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);

        for (var check = 1L; check <= whole.Checks; check++)
        {
            using var canceled = (PdfDocument)new PdfReader().Open(bytes, cancellationToken: Token);
            var listed = canceled.GetSignatures(cancellationToken: Token).Single();
            _ = canceled.GetRevisions(cancellationToken: Token);
            var monitor = new OperationMonitor(null, default, check);
            FluentActions.Invoking(() => canceled.ClassifyChangesUnder(listed, ref monitor)).Should().Throw<OperationCanceledException>($"check {check} of {whole.Checks}");
        }
    }

    /// <summary>
    /// A certified file whose metadata, written beside a comment taken out since, says how long its data is through object 51: the object stream that holds it says
    /// through object 42 where it starts, which the last revision writes alone, and the data then ends before the spaces that follow it.
    /// </summary>
    private static byte[] EndingElsewhere()
    {
        var signed = Compressed(SignedHistory.Signed("3", extraObjects: "42: 5"), "85     81", namesMember: true, start: "42 0 R", number: 51);
        signed = SignedFiles.Cover(signed, signed.Length);
        var catalog = SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /Metadata 50 0 R");
        var first = SignedHistory.Update(signed, $"{Commented}\n1: {catalog}\n50: << /Type /Metadata /Subtype /XML /Filter /ASCIIHexDecode /Length 51 0 R >>\\nstream\\n{string.Concat(Enumerable.Repeat("3C782F3E", 10))}>    \\nendstream");
        return SignedHistory.Update(SignedHistory.Update(first, Uncommented, freed: [28]), "42: 12");
    }

    private static byte[] Build(string docMdp, params string[] revisions) =>
        revisions.Aggregate(SignedHistory.Signed(docMdp), static (bytes, revision) =>
            revision[0] == '-' ? SignedHistory.Update(bytes, revision[1..], freed: [28]) : SignedHistory.Update(bytes, revision));

    /// <summary>
    /// Appends a revision that writes object stream 20, holding object <paramref name="number"/>, <paramref name="member"/>, under cross-reference
    /// stream 21, whose rows name the object itself where <paramref name="namesMember"/> says so; the first member starts at <paramref name="start"/>.
    /// </summary>
    private static byte[] Compressed(byte[] original, string member, bool namesMember, string start = "4", int number = 9)
    {
        var text = Encoding.Latin1.GetString(original);
        var previous = StartXRef(text);
        var held = $"{number} 0 " + member + "\n";
        var holder = text.Length;
        text += $"20 0 obj\n<< /Type /ObjStm /N 1 /First {start} /Length {held.Length} >>\nstream\n{held}endstream\nendobj\n";
        var at = text.Length;
        var rows = Row(1, holder) + Row(1, at) + (namesMember ? Row(2, 20) : string.Empty);
        text += $"21 0 obj\n<< /Type /XRef /Size 52 /W [1 4 1] /Index [{(namesMember ? $"20 2 {number} 1" : "20 2")}] /Root 1 0 R /Info 9 0 R /Prev {previous} /Length {rows.Length} >>\n"
            + $"stream\n{rows}\nendstream\nendobj\nstartxref\n{at}\n%%EOF\n";
        return Encoding.Latin1.GetBytes(text);
    }

    /// <summary>
    /// Appends a hybrid revision that frees the comment: a cross-reference stream, its dictionary with <paramref name="entries"/>, and a table whose trailer names it,
    /// and no document information.
    /// </summary>
    private static string Hybrid(string original, string objects, string entries)
    {
        var row = Row(0, 0);
        var stream = $"45 0 obj\n<< /Type /XRef /Size 46 /W [1 4 1] /Index [44 1] /Root 1 0 R {entries} /Length {row.Length} >>\nstream\n{row}\nendstream\nendobj\n";
        return Encoding.Latin1.GetString(SignedHistory.Update(Encoding.Latin1.GetBytes(original + stream), objects, freed: [28], trailer: $"/XRefStm {original.Length}"));
    }

    /// <summary>Gives <paramref name="text"/> with the row of object <paramref name="number"/> in its last table placing it at <paramref name="offset"/>.</summary>
    private static string PlacedAt(string text, int number, long offset)
    {
        var at = text.LastIndexOf("\nxref\n", StringComparison.Ordinal) + "\nxref\n".Length;

        while (true)
        {
            var end = text.IndexOf('\n', at);
            var head = text[at..end].Trim().Split(' ');
            var (first, count) = (int.Parse(head[0], CultureInfo.InvariantCulture), int.Parse(head[1], CultureInfo.InvariantCulture));

            if (number >= first && number < first + count)
            {
                var row = end + 1 + (20 * (number - first));
                return $"{text[..row]}{offset:D10}{text[(row + 10)..]}";
            }

            at = end + 1 + (20 * count);
        }
    }

    private static int Revisions(byte[] bytes)
    {
        using var document = new PdfReader().Open(bytes, cancellationToken: Token);
        var history = document.GetRevisions(cancellationToken: Token);
        history.IsReliable.Should().BeTrue();
        return history.Revisions.Count;
    }

    private static string StartXRef(string text) =>
        text[(text.LastIndexOf("startxref", StringComparison.Ordinal) + "startxref".Length)..text.LastIndexOf("%%EOF", StringComparison.Ordinal)].Trim();

    /// <summary>A cross-reference stream's row of widths 1, 4 and 1, its last field 0.</summary>
    private static string Row(int type, long field) =>
        Encoding.Latin1.GetString([(byte)type, (byte)(field >> 24), (byte)(field >> 16), (byte)(field >> 8), (byte)field, 0]);

    private static PdfSignatureChanges Classify(byte[] bytes)
    {
        using var document = (PdfDocument)new PdfReader().Open(bytes, cancellationToken: Token);
        return document.ClassifyChanges(document.GetSignatures(cancellationToken: Token).Single(), cancellationToken: Token);
    }

    /// <summary>Saves the update, whose verdict is that of the file read back.</summary>
    private static PdfChangeVerdict Save(PdfDocument document)
    {
        var output = new MemoryStream();
        document.Save(output, Update, cancellationToken: Token);
        return Classify(output.ToArray()).Verdict;
    }

    /// <summary>Writes another producer in the information's own object, 9.</summary>
    private static void EditProducer(PdfDocument document)
    {
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Producer"), new PdfString("Ours"u8.ToArray()));
        document.SetObject(new PdfObjectId(9, 0), info);
    }

    private static void SetProducer(PdfDocument document)
    {
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Producer"), new PdfString("Ours"u8.ToArray()));
        document.SetInfo(info);
    }
}
