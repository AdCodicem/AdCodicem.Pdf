using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The classification of the changes after a signature (M04 slice 7): each class from a minimal update, each attack of the
/// design, the permissions in force, and the reasons a classification is not made.
/// </summary>
public sealed class ChangeClassificationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void A_signature_over_the_newest_revision_is_intact()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed());
        var signature = document.GetSignatures(cancellationToken: Token).Single();

        var changes = document.ClassifyChanges(signature, cancellationToken: Token);

        changes.Verdict.Should().Be(PdfChangeVerdict.Intact);
        changes.NotAnalyzedReason.Should().BeNull();
        changes.Changes.Should().BeEmpty();
        changes.Signature.Should().BeSameAs(signature);
    }

    [Fact]
    public void An_update_that_writes_again_what_was_signed_leaves_the_signature_intact()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("1"), $"3: {SignedHistory.Page()}");

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.Intact);
        changes.Changes.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Id = new PdfObjectId(3, 0), Kind = PdfObjectChangeKind.Redefined, Class = PdfChangeClass.Unchanged, BrokenPermission = (PdfSignaturePermissionKind?)null });
    }

    [Theory]
    [InlineData("[4 0 R 6 0 R 50 0 R]", "[4 0 R 6 0 R]", "the signed revision's walk alone")]
    [InlineData("[4 0 R 6 0 R]", "[4 0 R 6 0 R 50 0 R]", "the newest revision's walk alone")]
    [InlineData("[4 0 R 6 0 R 50 0 R]", "[4 0 R 6 0 R 50 0 R 51 0 R]", "both walks")]
    public void A_guard_the_structure_walks_reach_after_the_comparison_is_reported_in_the_documents_diagnostics(string before, string after, string which)
    {
        // Annotation 50 is untouched, so the comparison never reads it; the walk of a view whose page lists it does, and its
        // nesting cut must outlive the view that met it.
        var deep = new string('[', 40) + new string(']', 40);
        var signed = SignedHistory.Signed(extraObjects: $"""
            3: {SignedHistory.Page(before)}
            50: << /Type /Annot /Subtype /Text /Rect [0 0 1 1] /Deep {deep} >>
            51: << /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>
            """);
        var bytes = SignedHistory.Update(signed, $"3: {SignedHistory.Page(after)}");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxNestingDepth = 16 } }).Open(bytes);
        var signature = document.GetSignatures(cancellationToken: Token).Single();

        document.ClassifyChanges(signature, cancellationToken: Token);

        document.Diagnostics.Should().Contain(entry => entry.Code.Value == "limit.nesting-depth", which);
    }

    [Fact]
    public void An_empty_update_leaves_the_signature_intact()
    {
        var changes = Classify(SignedHistory.Update(SignedHistory.Signed("1"), string.Empty));

        changes.Verdict.Should().Be(PdfChangeVerdict.Intact);
        changes.Changes.Should().BeEmpty();
    }

    [Fact]
    public void A_security_store_with_its_metadata_touch_is_allowed_under_a_certification_that_allows_no_change()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("1"), $"""
            1: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /DSS 20 0 R /Extensions << /ESIC << /BaseVersion /1.7 /ExtensionLevel 1 >> >>")}
            9: << /Producer (Second) >>
            20: << /Type /DSS /Certs [21 0 R] /VRI << /0123456789ABCDEF0123456789ABCDEF01234567 22 0 R >> >>
            21: {SignedHistory.Stream("certificate")}
            22: << /Cert [21 0 R] >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
        ClassOf(changes, 1).Should().Be(PdfChangeClass.SecurityStore);
        ClassOf(changes, 9).Should().Be(PdfChangeClass.Metadata);
        ClassOf(changes, 20).Should().Be(PdfChangeClass.SecurityStore);
        ClassOf(changes, 21).Should().Be(PdfChangeClass.SecurityStore);
        ClassOf(changes, 22).Should().Be(PdfChangeClass.SecurityStore);
        changes.Changes.Should().OnlyContain(change => change.BrokenPermission == null && change.FieldName == null);
    }

    [Fact]
    public void An_invisible_document_time_stamp_is_allowed_under_a_certification_that_allows_no_change()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("1"), $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 22 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}
            3: {SignedHistory.Page("[4 0 R 6 0 R 22 0 R]")}
            22: << /FT /Sig /T (Horodatage) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 23 0 R >>
            23: << /Type /DocTimeStamp /Filter /Adobe.PPKLite /SubFilter /ETSI.RFC3161 /Contents <00> >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
        changes.Changes.Should().OnlyContain(change => change.Class == PdfChangeClass.DocumentTimestamp, Describe(changes));
        changes.Changes.Single(change => change.Id.Number == 22).FieldName.Should().Be("Horodatage");
    }

    [Fact]
    public void A_time_stamp_drawn_on_the_page_is_a_signature_a_certification_that_allows_no_change_forbids()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("1"), $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 22 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}
            22: << /FT /Sig /T (Horodatage) /Type /Annot /Subtype /Widget /Rect [10 10 50 50] /P 3 0 R /V 23 0 R /AP << /N 24 0 R >> >>
            23: << /Type /DocTimeStamp /SubFilter /ETSI.RFC3161 /Contents <00> >>
            24: {SignedHistory.Stream("q Q", "/Type /XObject /Subtype /Form /BBox [0 0 40 40]")}
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges);
        ClassOf(changes, 22).Should().Be(PdfChangeClass.NewSignature);
        ClassOf(changes, 24).Should().Be(PdfChangeClass.NewSignature);
        changes.Changes.Single(change => change.Id.Number == 24).BrokenPermission.Should().Be(PdfSignaturePermissionKind.DocMdp);
    }

    [Theory]
    [InlineData("1", PdfChangeVerdict.ForbiddenChanges)]
    [InlineData("2", PdfChangeVerdict.AllowedChanges)]
    [InlineData("3", PdfChangeVerdict.AllowedChanges)]
    [InlineData("none", PdfChangeVerdict.AllowedChanges)]
    [InlineData(null, PdfChangeVerdict.AllowedChanges)]
    public void A_field_filled_in_is_a_fill_a_certification_allows_from_its_second_level(string? docMdp, PdfChangeVerdict verdict)
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed(docMdp), $"""
            6: {SignedHistory.TextField("/V (Jeanne) /AP << /N 24 0 R >>")}
            24: {SignedHistory.Stream("BT (Jeanne) Tj ET", "/Type /XObject /Subtype /Form /BBox [0 0 190 20]")}
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(verdict, Describe(changes));
        changes.Changes.Should().OnlyContain(change => change.Class == PdfChangeClass.FormFill && change.FieldName == "Name");
        changes.Changes.Should().OnlyContain(change => change.BrokenPermission == (verdict == PdfChangeVerdict.ForbiddenChanges ? PdfSignaturePermissionKind.DocMdp : null));
    }

    [Theory]
    [InlineData("1", PdfChangeVerdict.ForbiddenChanges)]
    [InlineData("2", PdfChangeVerdict.AllowedChanges)]
    public void A_signature_added_is_one_a_certification_allows_from_its_second_level(string docMdp, PdfChangeVerdict verdict)
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed(docMdp), $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 25 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}
            3: {SignedHistory.Page("[4 0 R 6 0 R 25 0 R]")}
            25: << /FT /Sig /T (Contreseing) /Type /Annot /Subtype /Widget /Rect [300 10 500 60] /P 3 0 R /V 26 0 R /AP << /N 27 0 R >> /Lock << /Action /All >> >>
            26: << /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 1 2 3] /Contents <00> >>
            27: {SignedHistory.Stream("q Q", "/Type /XObject /Subtype /Form /BBox [0 0 200 50]")}
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(verdict, Describe(changes));
        changes.Changes.Should().OnlyContain(change => change.Class == PdfChangeClass.NewSignature, Describe(changes));
        changes.Changes.Single(change => change.Id.Number == 25).FieldName.Should().Be("Contreseing");
    }

    [Fact]
    public void A_field_the_forms_list_names_under_a_generation_it_does_not_carry_rewritten_is_another_change()
    {
        // The reference reads as null, so the text field is no field of either revision: filling it in is no fill.
        var signed = SignedHistory.Signed(
            "2",
            extraObjects: $"1: {SignedHistory.Catalog(fields: "[4 0 R 6 1 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}",
            page: SignedHistory.Page("[4 0 R]"));
        var bytes = SignedHistory.Update(signed, $"6: {SignedHistory.TextField("/V (Jeanne)")}");

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 6).Should().Be(PdfChangeClass.Other, Describe(changes));
    }

    [Fact]
    public void An_empty_signature_field_signed_is_a_signature()
    {
        var unsigned = new TestPdfBuilder()
            .WithObject(1, SignedHistory.Catalog(fields: "[4 0 R 6 0 R 10 0 R]"))
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, SignedHistory.Page("[4 0 R 6 0 R 10 0 R]"))
            .WithObject(4, "<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 5 0 R >>")
            .WithObject(5, SignedFiles.Dictionary(entries: "/Reference [<< /TransformMethod /DocMDP /TransformParams << /P 2 >> >>]"))
            .WithObject(6, SignedHistory.TextField())
            .Stream(7, string.Empty, "BT ET")
            .WithObject(8, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
            .WithObject(10, "<< /FT /Sig /T (Second) /Type /Annot /Subtype /Widget /Rect [300 10 500 60] /P 3 0 R >>")
            .BuildClassic(1);
        unsigned = SignedFiles.Cover(unsigned, unsigned.Length);
        var bytes = SignedHistory.Update(unsigned, """
            10: << /FT /Sig /T (Second) /Type /Annot /Subtype /Widget /Rect [300 10 500 60] /P 3 0 R /V 11 0 R /Lock << /Action /All >> >>
            11: << /Type /Sig /ByteRange [0 1 2 3] /Contents <00> >>
            """, trailer: string.Empty);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        changes.Changes.Should().OnlyContain(change => change.Class == PdfChangeClass.NewSignature && change.FieldName == "Second");
    }

    [Theory]
    [InlineData("2", PdfChangeVerdict.ForbiddenChanges)]
    [InlineData("3", PdfChangeVerdict.AllowedChanges)]
    public void An_annotation_added_is_one_a_certification_allows_at_its_third_level(string docMdp, PdfChangeVerdict verdict)
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed(docMdp), $"""
            3: {SignedHistory.Page("[4 0 R 6 0 R 28 0 R]")}
            28: << /Type /Annot /Subtype /Text /Rect [500 700 520 720] /Contents (Relu) /Popup 29 0 R /AP << /N 30 0 R >> >>
            29: << /Type /Annot /Subtype /Popup /Rect [520 700 620 760] /Parent 28 0 R >>
            30: {SignedHistory.Stream("q Q", "/Type /XObject /Subtype /Form /BBox [0 0 20 20] /Resources << /Font << /F1 31 0 R >> >>")}
            31: << /Type /Font /Subtype /Type1 /BaseFont /Courier >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(verdict, Describe(changes));
        changes.Changes.Should().OnlyContain(change => change.Class == PdfChangeClass.Annotation, Describe(changes));
    }

    [Fact]
    public void An_annotation_removed_is_an_annotation_change()
    {
        var signed = SignedHistory.Signed("3", extraObjects: "28: << /Type /Annot /Subtype /Text /Rect [500 700 520 720] >>");
        var withNote = SignedHistory.Update(signed, $"3: {SignedHistory.Page("[4 0 R 6 0 R 28 0 R]")}");
        using var document = new PdfReader().Open(SignedHistory.Update(withNote, $"3: {SignedHistory.Page()}", freed: [28]));

        // The certification closes the first revision, which lists no comment: adding then removing it is no change of the page.
        var changes = document.ClassifyChanges(document.GetSignatures(cancellationToken: Token).Single(), cancellationToken: Token);

        changes.Changes.Should().ContainSingle(change => change.Id.Number == 3).Which.Class.Should().Be(PdfChangeClass.Unchanged);
        changes.Changes.Should().Contain(change => change.Id.Number == 28 && change.Kind == PdfObjectChangeKind.Freed);
    }

    [Fact]
    public void A_comment_listed_in_the_signed_revision_and_freed_after_is_an_annotation_change()
    {
        var signed = new TestPdfBuilder()
            .WithObject(1, SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> "))
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, SignedHistory.Page("[4 0 R 6 0 R 28 0 R]"))
            .WithObject(4, "<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 5 0 R >>")
            .WithObject(5, SignedFiles.Dictionary(entries: "/Reference [<< /TransformMethod /DocMDP /TransformParams << /P 3 >> >>]"))
            .WithObject(6, SignedHistory.TextField())
            .Stream(7, string.Empty, "BT ET")
            .WithObject(8, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
            .WithObject(28, "<< /Type /Annot /Subtype /Text /Rect [500 700 520 720] >>")
            .BuildClassic(1);
        var bytes = SignedHistory.Update(SignedFiles.Cover(signed, signed.Length), $"3: {SignedHistory.Page()}", freed: [28], trailer: string.Empty);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 3).Should().Be(PdfChangeClass.Annotation);
        ClassOf(changes, 28).Should().Be(PdfChangeClass.Annotation);
    }

    [Theory]
    [InlineData("1", PdfChangeVerdict.ForbiddenChanges)]
    [InlineData("2", PdfChangeVerdict.ForbiddenChanges)]
    [InlineData(null, PdfChangeVerdict.AllowedChanges)]
    public void A_metadata_change_alone_breaks_a_certification(string? docMdp, PdfChangeVerdict verdict)
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed(docMdp), "9: << /Producer (Edited) >>");

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(verdict);
        changes.Changes.Should().ContainSingle().Which.Class.Should().Be(PdfChangeClass.Metadata);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("2")]
    public void A_forbidden_change_beside_a_metadata_change_is_what_breaks_a_certification(string docMdp)
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed(docMdp), $"""
            7: {SignedHistory.Stream("BT (Forged) Tj ET")}
            9: << /Producer (Edited) >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        changes.Changes.Single(change => change.Id.Number == 7).BrokenPermission.Should().Be(PdfSignaturePermissionKind.DocMdp);
        changes.Changes.Single(change => change.Id.Number == 9).Should().BeEquivalentTo(
            new { Class = PdfChangeClass.Metadata, BrokenPermission = (PdfSignaturePermissionKind?)null });
    }

    [Theory]
    [InlineData("/Version /2.0")]
    [InlineData("/Extensions << /ESIC << /BaseVersion /1.7 /ExtensionLevel 1 >> >>")]
    [InlineData("/Version /2.0 /Extensions << /ESIC << /BaseVersion /1.7 /ExtensionLevel 1 >> >>")]
    public void A_version_raised_in_the_catalog_does_not_accompany_a_metadata_change(string raised)
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("2"), $"""
            1: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> " + raised)}
            9: << /Producer (Edited) >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 1).Should().Be(PdfChangeClass.SecurityStore);
        changes.Changes.Single(change => change.Id.Number == 9).BrokenPermission.Should().Be(PdfSignaturePermissionKind.DocMdp);
    }

    [Fact]
    public void A_security_store_written_in_the_catalog_beside_a_version_accompanies_a_metadata_change()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("1"), $"""
            1: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /Version /2.0 /DSS << /Certs [] >>")}
            9: << /Producer (Edited) >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 1).Should().Be(PdfChangeClass.SecurityStore);
        ClassOf(changes, 9).Should().Be(PdfChangeClass.Metadata);
    }

    [Fact]
    public void A_catalog_written_again_unchanged_does_not_accompany_a_metadata_change()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("2"), $"""
            1: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> ")}
            9: << /Producer (Edited) >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 1).Should().Be(PdfChangeClass.Unchanged);
        changes.Changes.Single(change => change.Id.Number == 9).BrokenPermission.Should().Be(PdfSignaturePermissionKind.DocMdp);
    }

    [Fact]
    public void A_new_metadata_stream_and_information_dictionary_are_metadata()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("2"), $"""
            1: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /Metadata 32 0 R")}
            6: {SignedHistory.TextField("/V (x)")}
            32: {SignedHistory.Stream("<x:xmpmeta xmlns:x='adobe:ns:meta/'/>", "/Type /Metadata /Subtype /XML")}
            33: << /Producer (New) >>
            """, trailer: "/Info 33 0 R");

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 1).Should().Be(PdfChangeClass.Metadata);
        ClassOf(changes, 32).Should().Be(PdfChangeClass.Metadata);
        ClassOf(changes, 33).Should().Be(PdfChangeClass.Metadata);
    }

    [Fact]
    public void An_object_nothing_refers_to_is_unreferenced_and_breaks_nothing()
    {
        var changes = Classify(SignedHistory.Update(SignedHistory.Signed("1"), "40: (orphan)"));

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
        changes.Changes.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Kind = PdfObjectChangeKind.Added, Class = PdfChangeClass.Unreferenced, BrokenPermission = (PdfSignaturePermissionKind?)null });
    }

    [Fact]
    public void An_object_of_the_signed_revision_redefined_and_no_longer_referred_to_is_unreferenced()
    {
        var signed = SignedHistory.Signed("1", extraObjects: "40: (spare)");

        var changes = Classify(SignedHistory.Update(signed, "40: (spare, rewritten)"));

        changes.Changes.Should().ContainSingle().Which.Class.Should().Be(PdfChangeClass.Unreferenced);
    }

    [Theory]
    [InlineData("1", PdfSignaturePermissionKind.DocMdp)]
    [InlineData(null, null)]
    public void A_content_stream_redefined_is_another_change_a_certification_forbids_and_an_approval_lists(string? docMdp, PdfSignaturePermissionKind? broken)
    {
        var changes = Classify(SignedHistory.Update(SignedHistory.Signed(docMdp), $"7: {SignedHistory.Stream("BT (Forged) Tj ET")}"));

        changes.Verdict.Should().Be(broken is null ? PdfChangeVerdict.AllowedChanges : PdfChangeVerdict.ForbiddenChanges);
        changes.Changes.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Class = PdfChangeClass.Other, BrokenPermission = broken });
    }

    public static TheoryData<string, string> Attacks => new()
    {
        // Shadow hide: the page shows an overlay the signed revision carried unseen.
        { "hide", $"3: {SignedHistory.Page(contents: "[7 0 R 41 0 R]")}" },

        // Shadow replace: the font the signed text uses is redefined.
        { "replace by font", "8: << /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding << /Differences [65 /B] >> >>" },

        // Shadow hide-and-replace: the page tree shows a page the signed revision carried unseen.
        { "hide-and-replace", "2: << /Type /Pages /Kids [42 0 R] /Count 1 >>" },

        // The font is redefined through the default resources of the form, which name it too.
        { "replace through the form's resources", $"1: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> ").Replace("/SigFlags 3", "/SigFlags 3 /DR << /Font << /F1 8 0 R >> >>", StringComparison.Ordinal)}\n8: << /Type /Font /Subtype /Type1 /BaseFont /Courier >>" },

        // A content stream put to another use: drawn as a comment's appearance instead.
        { "content turned into an annotation", $"3: {SignedHistory.Page("[4 0 R 6 0 R 7 0 R]")}\n7: << /Type /Annot /Subtype /Text /Rect [0 0 10 10] >>" },

        // A catalog key outside the classes: an action run as the document opens.
        { "open action", $"1: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /OpenAction << /S /JavaScript /JS (app.alert(1)) >>")}" },

        // The certification named by /Perms replaced.
        { "certification replaced", $"1: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 43 0 R >> ")}\n43: << /Type /Sig /Contents <00> >>" },

        // A text field added.
        { "field added", $"1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 44 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}\n44: << /FT /Tx /T (Extra) >>" },

        // A field removed.
        { "field removed", $"1: {SignedHistory.Catalog(fields: "[4 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}" },

        // The signed signature's field given an appearance once signed.
        { "signed field drawn again", $"4: << /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 300 300] /P 3 0 R /V 5 0 R /AP << /N 45 0 R >> >>\n45: {SignedHistory.Stream("q Q", "/Type /XObject /Subtype /Form /BBox [0 0 1 1]")}" },
    };

    [Theory]
    [MemberData(nameof(Attacks))]
    public void Each_attack_of_the_design_is_another_change_a_certification_forbids(string attack, string update)
    {
        var signed = SignedHistory.Signed(
            "2", extraObjects: $"41: {SignedHistory.Stream("BT (Overlay) Tj ET")}\n42: << /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>");

        var changes = Classify(SignedHistory.Update(signed, update));

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, $"{attack}: {Describe(changes)}");
        changes.Changes.Should().Contain(change => change.Class == PdfChangeClass.Other && change.BrokenPermission == PdfSignaturePermissionKind.DocMdp, attack);
    }

    [Fact]
    public void An_incremental_saving_attack_after_an_approval_signature_is_listed_and_allowed()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed(), $"""
            3: {SignedHistory.Page(contents: "[7 0 R 46 0 R]")}
            46: {SignedHistory.Stream("BT /F2 12 Tf (Appended) Tj ET")}
            47: << /Type /Font /Subtype /Type1 /BaseFont /Courier >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
        ClassOf(changes, 3).Should().Be(PdfChangeClass.Other);
        ClassOf(changes, 46).Should().Be(PdfChangeClass.Other);
        ClassOf(changes, 47).Should().Be(PdfChangeClass.Unreferenced);
        changes.Changes.Should().OnlyContain(change => change.BrokenPermission == null);
    }

    [Fact]
    public void A_field_appearance_over_signed_content_is_a_fill_of_the_named_field()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("2"), $"""
            6: {SignedHistory.TextField("/AP << /N 48 0 R >>")}
            48: {SignedHistory.Stream("1 1 1 rg 0 0 190 20 re f", "/Type /XObject /Subtype /Form /BBox [0 0 190 20]")}
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
        changes.Changes.Should().OnlyContain(change => change.Class == PdfChangeClass.FormFill && change.FieldName == "Name");
    }

    [Fact]
    public void An_appearance_resource_redefined_is_another_change_since_page_contents_may_use_it()
    {
        var signed = SignedHistory.Signed("2", extraObjects: "6: " + SignedHistory.TextField("/AP << /N 49 0 R >>") + "\n49: << /Type /XObject >>");
        var bytes = SignedHistory.Update(signed, $"""
            49: << /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /Font << /F1 8 0 R >> >> >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 49).Should().Be(PdfChangeClass.FormFill);
    }

    [Fact]
    public void An_object_put_to_a_structures_use_that_nothing_referred_to_in_the_signed_revision_takes_its_class()
    {
        var signed = SignedHistory.Signed("1", extraObjects: "50: (spare)");
        var bytes = SignedHistory.Update(signed, $"""
            1: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /DSS 50 0 R")}
            50: << /Type /DSS /Certs [] >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 50).Should().Be(PdfChangeClass.SecurityStore);
    }

    [Fact]
    public void An_object_put_to_a_structures_use_that_the_signed_revision_showed_is_another_change()
    {
        // The font the signed text uses becomes the security store.
        var bytes = SignedHistory.Update(SignedHistory.Signed("1"), $"""
            1: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /DSS 8 0 R")}
            8: << /Type /DSS /Certs [] >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges);
        ClassOf(changes, 8).Should().Be(PdfChangeClass.Other);
    }

    [Fact]
    public void A_security_store_renewed_in_place_under_a_catalog_written_in_the_trailer_is_a_security_store_update()
    {
        var catalog = SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /DSS 20 0 R");
        var signed = SignedHistory.Signed("1", root: catalog, extraObjects: $"""
            20: << /Type /DSS /Certs 23 0 R >>
            21: {SignedHistory.Stream("certificate")}
            23: [21 0 R]
            """);
        var bytes = SignedHistory.Update(signed, $"23: [21 0 R 24 0 R]\n24: {SignedHistory.Stream("another")}", root: catalog);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 23).Should().Be(PdfChangeClass.SecurityStore);
    }

    [Fact]
    public void What_only_a_redefined_orphan_refers_to_is_unreferenced()
    {
        var signed = SignedHistory.Signed("2", extraObjects: "30: << /Old true >>");

        var changes = Classify(SignedHistory.Update(signed, $"30: << /X 31 0 R >>\n31: {SignedHistory.Stream("BT ET")}"));

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 30).Should().Be(PdfChangeClass.Unreferenced);
        ClassOf(changes, 31).Should().Be(PdfChangeClass.Unreferenced);
    }

    [Theory]
    [InlineData("a page's resources", "40: << /Font << /F1 8 0 R /F2 41 0 R >> >>")]
    [InlineData("the catalog's names", "50: << /Dests 41 0 R >>")]
    public void An_object_only_a_redefined_structure_without_a_role_refers_to_is_found_without_walking_the_revision(string where, string update)
    {
        // Object 72, too long for an object, hangs from a catalog key no structure walk follows: only a walk of the whole
        // revision would read it. The page
        // and the catalog are untouched, and what the update redefines — the page's resources, the catalog's /Names — has
        // no role; the object it adds is found from the newest catalog and pages all the same (#734).
        var heavy = "<< /Pad (" + new string('x', 3000) + ") >>";
        var page = SignedHistory.Page().Replace("/Resources << /Font << /F1 8 0 R >> >>", "/Resources 40 0 R", StringComparison.Ordinal);
        var signed = SignedHistory.Signed(
            catalogEntries: "/Names 50 0 R /Extra 72 0 R ",
            extraObjects: $"""
                3: {page}
                40: << /Font << /F1 8 0 R >> >>
                50: << >>
                72: {heavy}
                """);
        var bytes = SignedHistory.Update(signed, $"{update}\n41: << /Type /Font /Subtype /Type1 /BaseFont /Courier >>");
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 2048 } }).Open(bytes);
        var signature = document.GetSignatures(cancellationToken: Token).Single();

        var first = document.ClassifyChanges(signature, cancellationToken: Token);

        ClassOf(first, 41).Should().Be(PdfChangeClass.Other, where);
        document.Diagnostics.Should().BeEmpty("nothing read object 72");
        document.ClassifyChanges(signature, cancellationToken: Token).Should().BeSameAs(first, "no guard cut a walk of the whole revision");
    }

    [Fact]
    public void An_object_found_among_the_later_objects_reads_nothing_more_of_the_file()
    {
        // Object 72, too long for an object, lies in the page's resources: only a walk of the whole revision would read it,
        // and none is needed — the orphan candidate 71 is referred to by the page the update redefines, and object 73,
        // freed, had no role.
        var heavy = "<< /Pad (" + new string('x', 3000) + ") >>";
        var page = SignedHistory.Page().Replace("/F1 8 0 R >>", "/F1 8 0 R >> /XObject << /Big 72 0 R >>", StringComparison.Ordinal);
        var signed = SignedHistory.Signed(extraObjects: $"3: {page}\n72: {heavy}\n73: (spare)");
        var bytes = SignedHistory.Update(signed, $"""
            3: {page.Replace("/Contents 7 0 R", "/Contents [7 0 R 71 0 R]", StringComparison.Ordinal)}
            71: {SignedHistory.Stream("BT ET")}
            """, freed: [73]);
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 2048 } }).Open(bytes);
        var signature = document.GetSignatures(cancellationToken: Token).Single();

        var first = document.ClassifyChanges(signature, cancellationToken: Token);

        ClassOf(first, 71).Should().Be(PdfChangeClass.Other);
        ClassOf(first, 73).Should().Be(PdfChangeClass.Other);
        document.ClassifyChanges(signature, cancellationToken: Token).Should().BeSameAs(first);
    }

    [Fact]
    public void A_security_store_renewed_in_place_is_a_security_store_update()
    {
        // The certification's reference names the catalog through /Data, as Acrobat writes: the store is still reached by
        // the store alone.
        var signed = SignedHistory.Signed("1", catalogEntries: "/DSS 20 0 R", extraObjects: $"""
            20: << /Type /DSS /Certs 23 0 R /VRI 25 0 R >>
            21: {SignedHistory.Stream("certificate")}
            23: [21 0 R]
            25: << /AAAA 26 0 R >>
            26: << /Cert [21 0 R] >>
            """);
        var bytes = SignedHistory.Update(signed, $"""
            23: [21 0 R 24 0 R]
            24: {SignedHistory.Stream("another certificate")}
            26: << /Cert [21 0 R 24 0 R] >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        changes.Changes.Should().OnlyContain(change => change.Class == PdfChangeClass.SecurityStore);
    }

    [Theory]
    [InlineData("/OCProperties << /OCGs [40 0 R] /D 41 0 R >> /DSS << /Certs [] /X 41 0 R >>", "41: << /OFF [40 0 R] >>", false)]
    [InlineData("/OpenAction << /S /JavaScript /JS 41 0 R >> /DSS << /Certs [41 0 R] >>", "41: (app.alert(2))", false)]
    [InlineData("/Metadata 41 0 R /DSS << /Certs [41 0 R] >>", "41: (rewritten)", false)]
    [InlineData("/OpenAction << /S /JavaScript /JS 41 0 R >> /DSS << /Certs [41 0 R] >>", "", true)]
    public void An_object_the_catalog_reaches_listed_in_the_store_too_is_no_store_update(string catalogEntries, string update, bool freed)
    {
        var signed = SignedHistory.Signed("1", catalogEntries: catalogEntries, extraObjects: "40: << /Type /OCG /Name (Layer) >>\n41: << /ON [40 0 R] >>");
        var bytes = freed ? SignedHistory.Update(signed, string.Empty, freed: [41]) : SignedHistory.Update(signed, update);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 41).Should().Be(PdfChangeClass.Other);
    }

    [Theory]
    [InlineData("/Action /Include /Fields [(.Name)]", true)]
    [InlineData("/Action /Exclude /Fields [(.Name)]", false)]
    public void A_lock_names_a_field_below_an_empty_partial_name(string fieldLock, bool forbidden)
    {
        var signed = SignedHistory.Signed(
            fieldLock: fieldLock,
            extraObjects: "1: " + SignedHistory.Catalog(fields: "[4 0 R 62 0 R]") +
                "\n62: << /T () /Kids [61 0 R] >>\n61: << /T (Name) /Parent 62 0 R /Kids [60 0 R] >>\n60: << /FT /Tx /T (Child) /Parent 61 0 R /Type /Annot /Subtype /Widget /Rect [10 10 200 30] >>");

        var changes = Classify(SignedHistory.Update(signed, "60: << /FT /Tx /T (Child) /Parent 61 0 R /Type /Annot /Subtype /Widget /Rect [10 10 200 30] /V (x) >>"));

        changes.Changes.Single().FieldName.Should().Be(".Name.Child");
        changes.Verdict.Should().Be(forbidden ? PdfChangeVerdict.ForbiddenChanges : PdfChangeVerdict.AllowedChanges);
    }

    [Theory]
    [InlineData("/DSS << /Certs [7 0 R] >>", false)]
    [InlineData("/DSS << /Certs [7 0 R] >>", true)]
    [InlineData("/DSS << /VRI 7 0 R >>", false)]
    [InlineData("/Metadata 7 0 R /DSS << >>", false)]
    public void A_page_content_stream_the_store_or_the_metadata_also_names_is_page_content(string catalogEntries, bool freed)
    {
        var signed = SignedHistory.Signed("1", catalogEntries: catalogEntries);
        var bytes = freed
            ? SignedHistory.Update(signed, $"3: {SignedHistory.Page(contents: "[]")}", freed: [7])
            : SignedHistory.Update(signed, $"7: {SignedHistory.Stream("BT (Forged) Tj ET")}\n20: << /Type /DSS >>");

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 7).Should().Be(PdfChangeClass.Other);
    }

    [Theory]
    [InlineData("6: " + "<< /FT /Tx /T (Name) /Type /Annot /Subtype /Widget /Rect [10 10 200 30] /P 3 0 R /AP << /N 7 0 R >> >>")]
    [InlineData("28: << /Type /Annot /Subtype /Text /Rect [0 0 10 10] /AP << /N 7 0 R >> >>")]
    public void A_page_content_stream_an_appearance_also_names_is_page_content(string holder)
    {
        var signed = SignedHistory.Signed("3", extraObjects: holder);
        signed = holder.StartsWith("28", StringComparison.Ordinal)
            ? SignedHistory.Update(SignedHistory.Signed("3", extraObjects: holder), $"3: {SignedHistory.Page("[4 0 R 6 0 R 28 0 R]")}")
            : signed;
        using var reference = new PdfReader().Open(signed);
        var revisions = reference.GetRevisions(cancellationToken: Token).Revisions.Count;
        var bytes = SignedHistory.Update(signed, $"7: {SignedHistory.Stream("BT (Forged) Tj ET")}");

        using var document = new PdfReader().Open(bytes);
        var signature = document.GetSignatures(cancellationToken: Token).Single();
        var changes = document.ClassifyChanges(signature, cancellationToken: Token);

        revisions.Should().BeGreaterThan(0);
        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        changes.Changes.Should().Contain(change => change.Id.Number == 7 && change.Class == PdfChangeClass.Other);
    }

    [Fact]
    public void A_fill_that_frees_the_appearance_it_replaces_is_a_fill()
    {
        var signed = SignedHistory.Signed("2", extraObjects: $"6: {SignedHistory.TextField("/AP << /N 10 0 R >>")}\n10: {SignedHistory.Stream("q Q", "/Type /XObject /Subtype /Form /BBox [0 0 1 1]")}");
        var bytes = SignedHistory.Update(signed, $"""
            6: {SignedHistory.TextField("/V (Jeanne) /AP << /N 24 0 R >>")}
            24: {SignedHistory.Stream("BT (Jeanne) Tj ET", "/Type /XObject /Subtype /Form /BBox [0 0 190 20]")}
            """, freed: [10]);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        changes.Changes.Single(change => change.Id.Number == 10).Should().BeEquivalentTo(new { Kind = PdfObjectChangeKind.Freed, Class = PdfChangeClass.FormFill, FieldName = "Name" });
    }

    [Fact]
    public void Default_resources_written_apart_and_redefined_by_a_fill_are_a_fill()
    {
        var catalog = SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> ").Replace("/SigFlags 3", "/SigFlags 3 /DR 11 0 R", StringComparison.Ordinal);
        var signed = SignedHistory.Signed("2", extraObjects: $"1: {catalog}\n11: << /Font << /Helv 8 0 R >> >>");
        var bytes = SignedHistory.Update(signed, $"""
            6: {SignedHistory.TextField("/V (x)")}
            11: << /Font << /Helv 8 0 R /ZaDb 12 0 R >> >>
            12: << /Type /Font /Subtype /Type1 /BaseFont /ZapfDingbats >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 11).Should().Be(PdfChangeClass.FormFill);
        ClassOf(changes, 12).Should().Be(PdfChangeClass.FormFill);
    }

    [Fact]
    public void A_newest_revision_without_its_end_of_file_marker_is_classified()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("2"), $"6: {SignedHistory.TextField("/V (x)")}");
        var text = Encoding.Latin1.GetString(bytes);
        var blanked = Encoding.Latin1.GetBytes(text[..text.LastIndexOf("%%EOF", StringComparison.Ordinal)] + "     \n");

        var changes = Classify(blanked);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        changes.Changes.Should().ContainSingle().Which.Class.Should().Be(PdfChangeClass.FormFill);
    }

    [Fact]
    public void A_qualified_name_heavier_than_an_object_is_left_out_of_the_changes()
    {
        // Each field of the chain shares the partial name 99: their qualified names would grow with the square of the chain.
        var chain = new StringBuilder();
        const int Depth = 64;

        for (var level = 0; level < Depth; level++)
        {
            var kids = level + 1 < Depth ? $"/Kids [{101 + level} 0 R]" : "/FT /Tx /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /V (x)";
            chain.Append(System.Globalization.CultureInfo.InvariantCulture, $"{100 + level}: << /T 99 0 R {kids} >>\n");
        }

        var name = new string('n', 2000);
        var bytes = SignedHistory.Update(SignedHistory.Signed("2"), $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 100 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}
            99: ({name})
            {chain}
            """);
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 64 * 1024 } }).Open(bytes);

        var changes = document.ClassifyChanges(document.GetSignatures(cancellationToken: Token).Single(), cancellationToken: Token);

        changes.Changes.Where(change => change.Id.Number >= 100).Should().Contain(change => change.FieldName == null);
        changes.Changes.Where(change => change.FieldName != null).Should().OnlyContain(change => change.FieldName!.Length <= 64 * 1024);
    }

    [Theory]
    [InlineData("/Action /Include /Fields [(Elsewhere)]", false, 1000, 56)]
    [InlineData("/Action /Include /Fields [(Elsewhere)]", true, 1019, 60)]
    [InlineData("/Action /Include /Fields [(Elsewhere)]", true, 1195, 61)]
    [InlineData("/Action /Exclude /Fields [(Elsewhere)]", false, 1000, 64)]
    [InlineData("/Action /All", false, 1000, 64)]
    [InlineData(null, false, 1000, 0)]
    public void The_names_a_lock_is_matched_against_weigh_no_more_in_all_than_an_object_and_past_it_lock_their_fields(
        string? fieldLock, bool secondLock, int parentLength, int locked)
    {
        // Each kid's name repeats its parent's: 64 of them cost several times what the lowered bound of 16 KB lets the check
        // make. A kid's name costs its parent's length and 5 — a period, k0 and two links —, once a revision and a lock. Under
        // two locks, a parent of 1,019 spends the bound to the byte on the eighth name, and one of 1,195 leaves it between
        // one name's cost and two.
        const int Kids = 64;
        var parent = new string('n', parentLength);
        var named = fieldLock is not null && !fieldLock.Contains("All", StringComparison.Ordinal);
        var kids = string.Join(' ', Enumerable.Range(0, Kids).Select(index => $"{200 + index} 0 R"));
        var signedKids = new StringBuilder();
        var filledKids = new StringBuilder();

        for (var index = 0; index < Kids; index++)
        {
            var kid = $"<< /Parent 100 0 R /T (k{index}) /FT /Tx /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /P 3 0 R";
            signedKids.Append(System.Globalization.CultureInfo.InvariantCulture, $"{200 + index}: {kid} >>\n");
            filledKids.Append(System.Globalization.CultureInfo.InvariantCulture, $"{200 + index}: {kid} /V (filled) >>\n");
        }

        var signed = SignedHistory.Signed(
            fieldLock: fieldLock,
            root: "50 0 R",
            extraObjects: $"""
                50: {SignedHistory.Catalog(fields: secondLock ? "[4 0 R 6 0 R 100 0 R 300 0 R]" : "[4 0 R 6 0 R 100 0 R]")}
                100: << /T ({parent}) /Kids [{kids}] >>
                300: << /FT /Sig /T (Second) /V 301 0 R /Lock << /Type /SigFieldLock /Action /Include /Fields [(Other)] >> >>
                301: << /Type /Sig /Contents <00> >>
                {signedKids}
                """);
        var bytes = SignedHistory.Update(signed, filledKids.ToString(), root: "50 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 16 * 1024 } }).Open(bytes);

        var changes = document.ClassifyChanges(
            document.GetSignatures(cancellationToken: Token).Single(signature => signature.FieldName == "Signature1"), cancellationToken: Token);

        changes.Changes.Should().HaveCount(Kids, Describe(changes));
        document.Diagnostics.Count(report => report.Code == PdfDiagnosticCode.LimitObject).Should().Be(named ? 1 : 0);
        changes.Changes.Count(change => change.BrokenPermission == PdfSignaturePermissionKind.FieldLock).Should().Be(locked, Describe(changes));
    }

    [Fact]
    public void The_links_of_a_chain_of_fields_without_a_string_name_count_against_the_names_a_lock_is_matched_against()
    {
        // A field named a, a chain of 2,000 fields whose /T is a number below it, and 16 kids filled at its end: each name
        // weighs a few bytes, and making it walks the whole chain.
        const int Chain = 2000;
        const int Kids = 16;
        var objects = new StringBuilder("100: << /T (a) /Kids [101 0 R] >>\n");
        var filled = new StringBuilder();

        for (var link = 1; link < Chain; link++)
        {
            objects.Append(System.Globalization.CultureInfo.InvariantCulture, $"{100 + link}: << /T 0 /Parent {99 + link} 0 R /Kids [{101 + link} 0 R] >>\n");
        }

        var kids = string.Join(' ', Enumerable.Range(0, Kids).Select(index => $"{5000 + index} 0 R"));
        objects.Append(System.Globalization.CultureInfo.InvariantCulture, $"{100 + Chain}: << /T 0 /Parent {99 + Chain} 0 R /Kids [{kids}] >>\n");

        for (var index = 0; index < Kids; index++)
        {
            var kid = $"<< /Parent {100 + Chain} 0 R /T (k{index}) /FT /Tx /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /P 3 0 R";
            objects.Append(System.Globalization.CultureInfo.InvariantCulture, $"{5000 + index}: {kid} >>\n");
            filled.Append(System.Globalization.CultureInfo.InvariantCulture, $"{5000 + index}: {kid} /V (filled) >>\n");
        }

        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(Elsewhere)]",
            root: "50 0 R",
            extraObjects: $"50: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 100 0 R]")}\n{objects}");
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 16 * 1024 } }).Open(
            SignedHistory.Update(signed, filled.ToString(), root: "50 0 R"));

        var changes = document.ClassifyChanges(document.GetSignatures(cancellationToken: Token).Single(), cancellationToken: Token);

        document.Diagnostics.Should().ContainSingle(report => report.Code == PdfDiagnosticCode.LimitObject);
        changes.Changes.Should().HaveCount(Kids).And.Contain(change => change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_name_heavier_than_an_object_on_its_own_is_reported_and_its_field_taken_as_locked(bool throwOnLimit)
    {
        // Two partial names of 10 KB, each object within the lowered bound, the name they make past it.
        var part = new string('n', 10 * 1024);
        var kid = $"<< /Parent 99 0 R /T ({part}) /FT /Tx /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /P 3 0 R";
        // A small field after it, which the bound left whole would let through: past it, every field is locked.
        const string Small = "<< /T (small) /FT /Tx /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /P 3 0 R";
        var signed = SignedHistory.Signed(fieldLock: "/Action /Include /Fields [(Elsewhere)]", extraObjects: $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 99 0 R 101 0 R]")}
            99: << /T ({part}) /Kids [100 0 R] >>
            100: {kid} >>
            101: {Small} >>
            """);
        var bytes = SignedHistory.Update(signed, $"100: {kid} /V (x) >>\n101: {Small} /V (x) >>");
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = throwOnLimit, Limits = new PdfReaderLimits { MaxObjectLength = 16 * 1024 } }).Open(
            bytes);
        var signature = document.GetSignatures(cancellationToken: Token).Single();

        if (throwOnLimit)
        {
            FluentActions.Invoking(() => document.ClassifyChanges(signature, cancellationToken: Token))
                .Should().Throw<PdfLimitExceededException>().Which.Message.Should().Contain("MaxObjectLength");
            return;
        }

        var changes = document.ClassifyChanges(signature, cancellationToken: Token);

        document.Diagnostics.Should().ContainSingle(report => report.Code == PdfDiagnosticCode.LimitObject);
        changes.Changes.Should().HaveCount(2).And.OnlyContain(change => change.BrokenPermission == PdfSignaturePermissionKind.FieldLock);
        changes.Changes.Single(change => change.Id.Number == 100).FieldName.Should().BeNull();
    }

    [Fact]
    public void The_prefixes_a_lock_looks_a_name_up_at_count_against_the_names_it_is_matched_against()
    {
        // A lock of 100 names of every odd length to 199, none matching, and 4 fields each named a.a.a… of 99 periods, one at
        // each odd length: each name weighs about 200 bytes, and looking it up hashes 9,801 characters (#776).
        const int Kids = 4;
        var lockNames = string.Join(' ', Enumerable.Range(0, 100).Select(index => $"({new string('x', (2 * index) + 1)})"));
        var prefix = string.Concat(Enumerable.Repeat("a.", 99));
        var objects = new StringBuilder();
        var filled = new StringBuilder();

        for (var index = 0; index < Kids; index++)
        {
            var field = $"<< /T ({prefix}k{index}) /FT /Tx /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /P 3 0 R";
            objects.Append(System.Globalization.CultureInfo.InvariantCulture, $"{200 + index}: {field} >>\n");
            filled.Append(System.Globalization.CultureInfo.InvariantCulture, $"{200 + index}: {field} /V (filled) >>\n");
        }

        var fields = string.Join(' ', Enumerable.Range(0, Kids).Select(index => $"{200 + index} 0 R"));
        var signed = SignedHistory.Signed(
            fieldLock: $"/Action /Include /Fields [{lockNames}]",
            root: "50 0 R",
            extraObjects: $"50: {SignedHistory.Catalog(fields: $"[4 0 R 6 0 R {fields}]")}\n{objects}");
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 16 * 1024 } }).Open(
            SignedHistory.Update(signed, filled.ToString(), root: "50 0 R"));

        var changes = document.ClassifyChanges(document.GetSignatures(cancellationToken: Token).Single(), cancellationToken: Token);

        document.Diagnostics.Should().ContainSingle(report => report.Code == PdfDiagnosticCode.LimitObject);
        changes.Changes.Should().HaveCount(Kids).And.Contain(change => change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Fact]
    public void A_whole_name_a_lock_looks_up_counts_against_the_names_it_is_matched_against()
    {
        // 4 fields named by 1,500 bytes, and a lock naming another of that length: making each name costs 1,501 a revision,
        // within the lowered bound for all eight, and looking it up whole as much again, past it (#776).
        const int Kids = 4;
        var objects = new StringBuilder();
        var filled = new StringBuilder();

        for (var index = 0; index < Kids; index++)
        {
            var field = $"<< /T ({new string((char)('a' + index), 1500)}) /FT /Tx /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /P 3 0 R";
            objects.Append(System.Globalization.CultureInfo.InvariantCulture, $"{200 + index}: {field} >>\n");
            filled.Append(System.Globalization.CultureInfo.InvariantCulture, $"{200 + index}: {field} /V (filled) >>\n");
        }

        var fields = string.Join(' ', Enumerable.Range(0, Kids).Select(index => $"{200 + index} 0 R"));
        var signed = SignedHistory.Signed(
            fieldLock: $"/Action /Include /Fields [({new string('x', 1500)})]",
            root: "50 0 R",
            extraObjects: $"50: {SignedHistory.Catalog(fields: $"[4 0 R 6 0 R {fields}]")}\n{objects}");
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 16 * 1024 } }).Open(
            SignedHistory.Update(signed, filled.ToString(), root: "50 0 R"));

        var changes = document.ClassifyChanges(document.GetSignatures(cancellationToken: Token).Single(), cancellationToken: Token);

        document.Diagnostics.Should().ContainSingle(report => report.Code == PdfDiagnosticCode.LimitObject);
        changes.Changes.Should().Contain(change => change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Theory]
    [InlineData("/Action /Include /Fields [(Elsewhere)]", null)]
    [InlineData("/Action /Exclude /Fields [(Elsewhere)]", PdfSignaturePermissionKind.FieldLock)]
    public void A_field_whose_name_is_no_string_is_locked_only_by_a_lock_that_excludes_names(string fieldLock, PdfSignaturePermissionKind? broken)
    {
        // Its /T is a number, and no field above it has one: the check has no name to make or to look up.
        const string Field = "<< /T 0 /FT /Tx /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /P 3 0 R";
        var signed = SignedHistory.Signed(
            fieldLock: fieldLock,
            root: "50 0 R",
            extraObjects: $"50: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 200 0 R]")}\n200: {Field} >>");

        var changes = Classify(SignedHistory.Update(signed, $"200: {Field} /V (filled) >>", root: "50 0 R"));

        changes.Changes.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { FieldName = (string?)null, BrokenPermission = broken }, Describe(changes));
    }

    [Fact]
    public void A_lock_shared_by_many_distinct_signatures_is_matched_once()
    {
        const int Fields = 2000;
        var names = string.Join(' ', Enumerable.Range(0, Fields).Select(index => $"(f{index})"));
        var fields = string.Join(' ', Enumerable.Range(0, Fields).Select(index => $"{200 + index} 0 R"));
        var objects = new StringBuilder($"10: << /Type /SigFieldLock /Action /Include /Fields [{names} (Name)] >>\n");

        for (var index = 0; index < Fields; index++)
        {
            objects.Append(System.Globalization.CultureInfo.InvariantCulture, $"{200 + index}: << /FT /Sig /T (s{index}) /V {3000 + index} 0 R /Lock 10 0 R >>\n");
            objects.Append(System.Globalization.CultureInfo.InvariantCulture, $"{3000 + index}: << /Type /Sig /Contents <00> >>\n");
        }

        objects.Append(System.Globalization.CultureInfo.InvariantCulture, $"1: {SignedHistory.Catalog(fields: $"[4 0 R 6 0 R {fields}]")}\n");
        var bytes = SignedHistory.Update(SignedHistory.Signed(extraObjects: objects.ToString()), $"6: {SignedHistory.TextField("/V (x)")}");
        using var document = new PdfReader().Open(bytes);
        var signature = document.GetSignatures(cancellationToken: Token).Single(candidate => candidate.FieldName == "Signature1");
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var changes = document.ClassifyChanges(signature, cancellationToken: Token);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10), "the lock the signatures share is matched once");
        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, "the shared lock includes the field filled");
    }

    [Fact]
    public void A_lock_shared_by_many_fields_and_a_long_dotted_name_are_matched_in_linear_time()
    {
        const int Fields = 2000;
        var names = string.Join(' ', Enumerable.Range(0, Fields).Select(index => $"(f{index})"));
        var fields = string.Join(' ', Enumerable.Range(0, Fields).Select(index => $"{200 + index} 0 R"));
        var objects = new StringBuilder($"10: << /Type /SigFieldLock /Action /Include /Fields [{names}] >>\n");

        for (var index = 0; index < Fields; index++)
        {
            objects.Append(System.Globalization.CultureInfo.InvariantCulture, $"{200 + index}: << /FT /Sig /T (s{index}) /V 5 0 R /Lock 10 0 R >>\n");
        }

        objects.Append(System.Globalization.CultureInfo.InvariantCulture, $"1: {SignedHistory.Catalog(fields: $"[4 0 R 6 0 R {fields}]")}\n");
        var signed = SignedHistory.Signed(extraObjects: objects.ToString());
        var dotted = new string('.', 1_000_000) + "x";
        var bytes = SignedHistory.Update(signed, $"6: << /FT /Tx /T ({dotted}) /Type /Annot /Subtype /Widget /Rect [10 10 200 30] /V (x) >>");
        using var document = new PdfReader().Open(bytes);
        var signature = document.GetSignatures(cancellationToken: Token)[0];
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var changes = document.ClassifyChanges(signature, cancellationToken: Token);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10), "a million periods cost their length once");
        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, "the dotted name is none the lock includes");
    }

    [Fact]
    public void An_entry_given_back_to_bytes_the_signed_revision_freed_is_an_addition()
    {
        // The first revision writes object 51, a page overlay, but its table frees it; the update's table names it again,
        // at the same bytes, and the page draws it.
        var signed = SignedHistory.Signed("2", extraObjects: $"51: {SignedHistory.Stream("BT (Hidden) Tj ET")}");
        var text = Encoding.Latin1.GetString(signed);
        var offset = text.IndexOf("51 0 obj", StringComparison.Ordinal);
        var freed = FreeInFirstTable(signed, 51);
        var bytes = SignedHistory.Update(freed, $"3: {SignedHistory.Page(contents: "[7 0 R 51 0 R]")}");
        bytes = PointAt(bytes, 51, offset);

        var changes = Classify(bytes);

        changes.Changes.Should().Contain(change => change.Id.Number == 51 && change.Kind == PdfObjectChangeKind.Added && change.Class == PdfChangeClass.Other, Describe(changes));
        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges);
    }

    [Theory]
    [InlineData("/Action /Include /Fields [(Name)]", true)]
    [InlineData("/Action /Include /Fields [(Other)]", false)]
    [InlineData("/Action /Exclude /Fields [(Name)]", false)]
    [InlineData("/Action /Exclude /Fields [(Other)]", true)]
    [InlineData("/Action /All", true)]
    [InlineData("/Action /Unknown /Fields [(Other)]", true)]
    [InlineData("/Fields [(Other)]", true)]
    [InlineData("/Action /Include", true)]
    [InlineData("/Action /Include /Fields [(Other) /Name]", true)]
    public void A_field_lock_forbids_filling_in_the_fields_it_names_and_one_unreadable_locks_every_field(string fieldLock, bool locked)
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed(fieldLock: fieldLock), $"6: {SignedHistory.TextField("/V (x)")}");

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(locked ? PdfChangeVerdict.ForbiddenChanges : PdfChangeVerdict.AllowedChanges);
        changes.Changes.Single().BrokenPermission.Should().Be(locked ? PdfSignaturePermissionKind.FieldLock : null);
    }

    [Theory]
    [InlineData("Name", true)]
    [InlineData("Name.Child", true)]
    [InlineData("Named", false)]
    public void A_lock_on_a_field_locks_the_fields_below_it(string locked, bool forbidden)
    {
        var signed = SignedHistory.Signed(
            fieldLock: $"/Action /Include /Fields [({locked})]",
            extraObjects: "6: << /T (Name) /Kids [60 0 R] >>\n60: << /FT /Tx /T (Child) /Parent 6 0 R /Type /Annot /Subtype /Widget /Rect [10 10 200 30] >>");

        var changes = Classify(SignedHistory.Update(signed, "60: << /FT /Tx /T (Child) /Parent 6 0 R /Type /Annot /Subtype /Widget /Rect [10 10 200 30] /V (x) >>"));

        changes.Changes.Single().FieldName.Should().Be("Name.Child");
        changes.Verdict.Should().Be(forbidden ? PdfChangeVerdict.ForbiddenChanges : PdfChangeVerdict.AllowedChanges);
    }

    [Fact]
    public void A_lock_written_in_the_signatures_field_mdp_reference_forbids_as_its_lock_does()
    {
        var signed = SignedHistory.Signed();
        var text = Encoding.Latin1.GetString(signed).Replace(
            "/ByteRange", "/Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [(Name)] >> >>] /ByteRange", StringComparison.Ordinal);
        signed = SignedFiles.Cover(Rebuilt(text), Rebuilt(text).Length);

        var changes = Classify(SignedHistory.Update(signed, $"6: {SignedHistory.TextField("/V (x)")}"));

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges);
    }

    [Fact]
    public void A_lock_on_another_fields_field_alone_is_another_change_of_a_locked_field()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed(fieldLock: "/Action /All"), $"6: {SignedHistory.TextField("/Rect [0 0 500 500]")}");

        var changes = Classify(bytes);

        changes.Changes.Single().Should().BeEquivalentTo(new { Class = PdfChangeClass.Other, BrokenPermission = PdfSignaturePermissionKind.FieldLock, FieldName = "Name" });
    }

    [Theory]
    [InlineData("0")]
    [InlineData("4")]
    [InlineData("/Two")]
    public void A_docmdp_permission_out_of_range_is_read_as_the_most_restrictive(string permission)
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed(permission), $"6: {SignedHistory.TextField("/V (x)")}");

        Classify(bytes).Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges);
    }

    [Fact]
    public void A_later_signatures_certification_does_not_reach_back_to_an_earlier_signature()
    {
        // The approval closes the first revision; a certification closes the second; the fill after it breaks the
        // certification, not the approval, which declares nothing.
        var first = SignedHistory.Signed();
        var certified = SignedHistory.Update(first, $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 61 0 R]", entries: "/Perms << /DocMDP 62 0 R >> ")}
            61: << /FT /Sig /T (Certification) /V 62 0 R >>
            62: << /Type /Sig /ByteRange [0 1 2 3] /Contents <00> /Reference [<< /TransformMethod /DocMDP /TransformParams << /P 1 >> >>] >>
            """);
        using var document = new PdfReader().Open(SignedHistory.Update(certified, $"6: {SignedHistory.TextField("/V (x)")}"));
        var signatures = document.GetSignatures(cancellationToken: Token);
        var approval = signatures.Single(signature => signature.FieldName == "Signature1");

        var changes = document.ClassifyChanges(approval, cancellationToken: Token);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
    }

    [Fact]
    public void A_usage_rights_signature_added_to_perms_is_a_signature()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("2"), $"""
            1: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R /UR3 63 0 R >> ")}
            63: << /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 1 2 3] /Contents <00> >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 1).Should().Be(PdfChangeClass.NewSignature);
        ClassOf(changes, 63).Should().Be(PdfChangeClass.NewSignature);
    }

    [Theory]
    [InlineData(0, "Name")]
    [InlineData(1, null)]
    public void A_qualified_name_as_heavy_as_an_object_may_be_is_kept_and_one_byte_more_is_left_out(int excess, string? kept)
    {
        const int Bound = 4096;
        var parent = new string('p', 2000);
        var child = new string('c', Bound - parent.Length - 1 + excess);
        var bytes = SignedHistory.Update(SignedHistory.Signed("2"), $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 100 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}
            100: << /T ({parent}) /Kids [101 0 R] >>
            101: << /FT /Tx /T ({child}) /Parent 100 0 R /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /V (x) >>
            """);
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = Bound } }).Open(bytes);

        var changes = document.ClassifyChanges(document.GetSignatures(cancellationToken: Token).Single(), cancellationToken: Token);

        changes.Changes.Single(change => change.Id.Number == 101).FieldName.Should().Be(kept is null ? null : $"{parent}.{child}");
    }

    [Fact]
    public void An_appearance_of_a_comment_turned_into_a_field_and_redefined_is_another_change()
    {
        var signed = SignedHistory.Signed("2", extraObjects: $"""
            3: {SignedHistory.Page("[4 0 R 6 0 R 28 0 R]")}
            28: << /Type /Annot /Subtype /Text /Rect [0 0 10 10] /AP << /N 30 0 R >> >>
            30: {SignedHistory.Stream("q Q", "/Type /XObject /Subtype /Form /BBox [0 0 10 10]")}
            """);
        var bytes = SignedHistory.Update(signed, $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 28 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}
            30: {SignedHistory.Stream("BT (Forged) Tj ET", "/Type /XObject /Subtype /Form /BBox [0 0 10 10]")}
            """);

        var changes = Classify(bytes);

        ClassOf(changes, 30).Should().Be(PdfChangeClass.Other, Describe(changes));
    }

    [Fact]
    public void A_field_lock_written_apart_forbids_filling_in_the_fields_it_names()
    {
        var signed = SignedHistory.Signed(extraObjects: """
            4: << /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 5 0 R /Lock 10 0 R >>
            10: << /Type /SigFieldLock /Action /Include /Fields [(Name)] >>
            """);

        var changes = Classify(SignedHistory.Update(signed, $"6: {SignedHistory.TextField("/V (x)")}"));

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        changes.Changes.Single().BrokenPermission.Should().Be(PdfSignaturePermissionKind.FieldLock);
    }

    [Fact]
    public void A_certification_whose_signature_names_no_docmdp_reference_allows_no_fill()
    {
        // The signatures' permissions read a certification without its DocMDP transform as the most restrictive level.
        var signed = SignedHistory.Signed(catalogEntries: "/Perms << /DocMDP 5 0 R >> ");

        var changes = Classify(SignedHistory.Update(signed, $"6: {SignedHistory.TextField("/V (x)")}"));

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        changes.Changes.Single().BrokenPermission.Should().Be(PdfSignaturePermissionKind.DocMdp);
    }

    [Fact]
    public void An_xfa_array_of_an_odd_length_is_walked_to_its_last_pair()
    {
        var catalog = SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> ").Replace("/SigFlags 3", "/SigFlags 3 /XFA [(datasets) 11 0 R (template)]", StringComparison.Ordinal);
        var signed = SignedHistory.Signed("2", extraObjects: $"1: {catalog}\n11: {SignedHistory.Stream("<xfa:datasets/>")}");

        var changes = Classify(SignedHistory.Update(signed, $"11: {SignedHistory.Stream("<xfa:datasets>x</xfa:datasets>")}"));

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 11).Should().Be(PdfChangeClass.FormFill);
    }

    [Fact]
    public void A_widget_rectangle_of_three_numbers_shows_nothing()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("1"), $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 22 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}
            3: {SignedHistory.Page("[4 0 R 6 0 R 22 0 R]")}
            22: << /FT /Sig /T (Horodatage) /Type /Annot /Subtype /Widget /Rect [0 0 10] /P 3 0 R /V 23 0 R >>
            23: << /Type /DocTimeStamp /SubFilter /ETSI.RFC3161 /Contents <00> >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 22).Should().Be(PdfChangeClass.DocumentTimestamp);
    }

    [Fact]
    public void A_field_mdp_reference_shared_by_many_fields_and_a_long_dotted_name_are_matched_in_linear_time()
    {
        const int Fields = 2000;
        var names = string.Join(' ', Enumerable.Range(0, Fields).Select(index => $"(f{index})"));
        var fields = string.Join(' ', Enumerable.Range(0, Fields).Select(index => $"{200 + index} 0 R"));
        var builder = new TestPdfBuilder()
            .WithObject(1, SignedHistory.Catalog(fields: $"[4 0 R 6 0 R {fields}]"))
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, SignedHistory.Page())
            .WithObject(4, "<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 5 0 R >>")
            .WithObject(5, SignedFiles.Dictionary(entries: $"/Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [{names}] >> >>]"))
            .WithObject(6, SignedHistory.TextField())
            .Stream(7, string.Empty, "BT ET")
            .WithObject(8, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        for (var index = 0; index < Fields; index++)
        {
            builder.WithObject(200 + index, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"<< /FT /Sig /T (s{index}) /V 5 0 R >>"));
        }

        var signed = builder.BuildClassic(1);
        var dotted = new string('.', 1_000_000) + "x";
        var bytes = SignedHistory.Update(SignedFiles.Cover(signed, signed.Length), $"6: << /FT /Tx /T ({dotted}) /Type /Annot /Subtype /Widget /Rect [10 10 200 30] /V (x) >>", trailer: string.Empty);
        using var document = new PdfReader().Open(bytes);
        var signature = document.GetSignatures(cancellationToken: Token)[0];
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var changes = document.ClassifyChanges(signature, cancellationToken: Token);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10), "the shared reference is read once");
        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
    }

    [Fact]
    public void The_token_is_checked_once_for_each_object_a_walk_enters()
    {
        const int Extra = 500;

        // The fields are entered by the walk of each revision's structures; the fonts, which no structure reaches, by the walk
        // that asks whether the orphan is referred to.
        static (byte[] Walked, byte[] Reached) Files(int extra)
        {
            var fieldList = string.Join(' ', Enumerable.Range(0, extra).Select(index => $"{300 + index} 0 R"));
            var fieldObjects = string.Concat(Enumerable.Range(0, extra).Select(index => $"\n{300 + index}: << /FT /Tx /T (t{index}) >>"));
            var fonts = string.Concat(Enumerable.Range(0, extra).Select(index => $" /G{index} {300 + extra + index} 0 R"));
            var fontObjects = string.Concat(Enumerable.Range(0, extra).Select(index => $"\n{300 + extra + index}: << /Type /Font /Subtype /Type1 /BaseFont /Courier >>"));
            var walked = SignedHistory.Update(
                SignedHistory.Signed(extraObjects: $"1: {SignedHistory.Catalog(fields: $"[4 0 R 6 0 R {fieldList}]")}{fieldObjects}"),
                $"6: {SignedHistory.TextField("/V (x)")}");
            var reached = SignedHistory.Update(
                SignedHistory.Signed(extraObjects: $"3: {SignedHistory.Page().Replace("/F1 8 0 R", "/F1 8 0 R" + fonts, StringComparison.Ordinal)}{fontObjects}"),
                "40: (orphan)");
            return (walked, reached);
        }

        var (smallWalked, smallReached) = Files(0);
        var (largeWalked, largeReached) = Files(Extra);

        (ChecksOf(largeWalked) - ChecksOf(smallWalked)).Should().BeGreaterThanOrEqualTo(2 * Extra, "each field is entered in both revisions");
        (ChecksOf(largeReached) - ChecksOf(smallReached)).Should().BeGreaterThanOrEqualTo(Extra, "each font is reached from the newest trailer");
    }

    private static long ChecksOf(byte[] bytes)
    {
        using var document = new PdfReader().Open(bytes);
        var signature = document.GetSignatures(cancellationToken: Token).Single();
        _ = document.GetRevisions(cancellationToken: Token);
        var monitor = default(OperationMonitor);
        document.ClassifyChangesUnder(signature, ref monitor);
        return monitor.Checks;
    }

    [Fact]
    public void An_object_the_information_dictionary_listed_turned_into_the_forms_resources_is_another_change()
    {
        var catalog = SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> ").Replace("/SigFlags 3", "/SigFlags 3 /DR 41 0 R", StringComparison.Ordinal);
        var signed = SignedHistory.Signed("2", extraObjects: "9: << /Producer (First) /Note 41 0 R >>\n41: << /Text (noted) >>");
        var bytes = SignedHistory.Update(signed, $"""
            1: {catalog}
            41: << /Font << /F1 8 0 R >> >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 41).Should().Be(PdfChangeClass.Other);
    }

    [Fact]
    public void An_appearance_handed_over_to_another_comment_and_redefined_is_another_change()
    {
        var signed = SignedHistory.Signed("3", extraObjects: $"""
            3: {SignedHistory.Page("[4 0 R 6 0 R 28 0 R]")}
            28: << /Type /Annot /Subtype /Text /Rect [0 0 10 10] /AP << /N 30 0 R >> >>
            30: {SignedHistory.Stream("q Q", "/Type /XObject /Subtype /Form /BBox [0 0 10 10]")}
            """);
        var bytes = SignedHistory.Update(signed, $"""
            3: {SignedHistory.Page("[4 0 R 6 0 R 28 0 R 29 0 R]")}
            28: << /Type /Annot /Subtype /Text /Rect [0 0 10 10] >>
            29: << /Type /Annot /Subtype /Text /Rect [20 20 30 30] /AP << /N 30 0 R >> >>
            30: {SignedHistory.Stream("BT (Forged) Tj ET", "/Type /XObject /Subtype /Form /BBox [0 0 10 10]")}
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 30).Should().Be(PdfChangeClass.Other);
    }

    [Fact]
    public void An_appearance_of_a_widget_that_becomes_a_field_of_its_own_and_redefined_is_another_change()
    {
        var signed = SignedHistory.Signed("2", extraObjects: $"""
            3: {SignedHistory.Page("[4 0 R 60 0 R]")}
            6: << /FT /Tx /T (Name) /Kids [60 0 R] >>
            60: << /Parent 6 0 R /Type /Annot /Subtype /Widget /Rect [10 10 200 30] /AP << /N 61 0 R >> >>
            61: {SignedHistory.Stream("q Q", "/Type /XObject /Subtype /Form /BBox [0 0 190 20]")}
            """);
        var bytes = SignedHistory.Update(signed, $"""
            60: << /T (Part) /Parent 6 0 R /Type /Annot /Subtype /Widget /Rect [10 10 200 30] /AP << /N 61 0 R >> >>
            61: {SignedHistory.Stream("BT (Forged) Tj ET", "/Type /XObject /Subtype /Form /BBox [0 0 190 20]")}
            """);

        var changes = Classify(bytes);

        ClassOf(changes, 61).Should().Be(PdfChangeClass.Other, Describe(changes));
    }

    [Fact]
    public void A_page_content_stream_a_comment_also_draws_freed_is_page_content()
    {
        var signed = SignedHistory.Signed("3", extraObjects: $"""
            3: {SignedHistory.Page("[4 0 R 6 0 R 28 0 R]")}
            28: << /Type /Annot /Subtype /Text /Rect [0 0 10 10] /AP << /N 7 0 R >> >>
            """);

        var changes = Classify(SignedHistory.Update(signed, $"3: {SignedHistory.Page("[4 0 R 6 0 R 28 0 R]", contents: "[]")}", freed: [7]));

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 7).Should().Be(PdfChangeClass.Other);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_appearance_of_a_signed_signature_redefined_or_freed_is_another_change(bool freed)
    {
        var signed = SignedHistory.Signed("2", extraObjects: $"""
            4: << /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 5 0 R /AP << /N 10 0 R >> >>
            10: {SignedHistory.Stream("q Q", "/Type /XObject /Subtype /Form /BBox [0 0 1 1]")}
            """);
        var bytes = freed
            ? SignedHistory.Update(signed, string.Empty, freed: [10])
            : SignedHistory.Update(signed, $"10: {SignedHistory.Stream("BT (Forged) Tj ET", "/Type /XObject /Subtype /Form /BBox [0 0 1 1]")}");

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 10).Should().Be(PdfChangeClass.Other);
    }

    [Fact]
    public void The_appearance_of_a_field_removed_freed_is_another_change()
    {
        var signed = SignedHistory.Signed("2", extraObjects: $"6: {SignedHistory.TextField("/AP << /N 10 0 R >>")}\n10: {SignedHistory.Stream("q Q", "/Type /XObject /Subtype /Form /BBox [0 0 1 1]")}");
        var bytes = SignedHistory.Update(signed, $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}
            3: {SignedHistory.Page("[4 0 R]")}
            """, freed: [6, 10]);

        var changes = Classify(bytes);

        changes.Changes.Single(change => change.Id.Number == 10).Should().BeEquivalentTo(new { Kind = PdfObjectChangeKind.Freed, Class = PdfChangeClass.Other }, Describe(changes));
    }

    [Theory]
    [InlineData("renamed and filled")]
    [InlineData("renamed")]
    [InlineData("moved under a new parent")]
    [InlineData("removed from the form")]
    [InlineData("removed and freed")]
    public void A_field_the_signed_revision_locked_by_name_stays_locked_however_a_later_revision_renames_or_removes_it(string edit)
    {
        // The lock names Name as the signed revision named it: a change that takes field 6 out of that name is the lock's (#759).
        var signed = SignedHistory.Signed(fieldLock: "/Action /Include /Fields [(Name)]");
        var (objects, freed) = edit switch
        {
            "renamed and filled" => ($"6: {SignedHistory.TextField("/V (Ada)").Replace("(Name)", "(Other)", StringComparison.Ordinal)}", (int[]?)null),
            "renamed" => ($"6: {SignedHistory.TextField().Replace("(Name)", "(Other)", StringComparison.Ordinal)}", null),
            "moved under a new parent" => ($"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 10 0 R]")}
                6: {SignedHistory.TextField("/Parent 10 0 R")}
                10: << /T (Group) /Kids [6 0 R] >>
                """, null),
            "removed from the form" => ($"1: {SignedHistory.Catalog(fields: "[4 0 R]")}", null),
            _ => ($"""
                1: {SignedHistory.Catalog(fields: "[4 0 R]")}
                3: {SignedHistory.Page("[4 0 R]")}
                """, new[] { 6 }),
        };

        var changes = Classify(SignedHistory.Update(signed, objects, freed));

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        changes.Changes.Should().Contain(change => change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Theory]
    [InlineData("parent renamed")]
    [InlineData("parent moved under a new field")]
    [InlineData("parent removed from the form")]
    [InlineData("widget taken out of the locked field's kids")]
    public void A_change_above_or_inside_a_locked_field_is_the_locks(string edit)
    {
        // Client.Name is locked; field 10, Client, holds it, and the update changes Client or the list of Name's widgets.
        // Renaming, moving or removing Client renames, moves or removes Client.Name (#759).
        var widgets = edit.StartsWith("widget", StringComparison.Ordinal);
        var signed = SignedHistory.Signed(
            fieldLock: widgets ? "/Action /Include /Fields [(Client)]" : "/Action /Include /Fields [(Client.Name)]",
            extraObjects: widgets
                ? $"""
                    1: {SignedHistory.Catalog(fields: "[4 0 R 10 0 R]")}
                    6: << /Type /Annot /Subtype /Widget /Rect [10 10 200 30] /P 3 0 R /Parent 10 0 R >>
                    10: << /FT /Tx /T (Client) /Kids 12 0 R >>
                    12: [6 0 R 13 0 R]
                    13: << /Type /Annot /Subtype /Widget /Rect [10 40 200 60] /P 3 0 R /Parent 10 0 R >>
                    """
                : $"""
                    1: {SignedHistory.Catalog(fields: "[4 0 R 10 0 R]")}
                    6: {SignedHistory.TextField("/Parent 10 0 R")}
                    10: << /T (Client) /Kids [6 0 R] >>
                    """);
        var objects = edit switch
        {
            "parent renamed" => "10: << /T (Client2) /Kids [6 0 R] >>",
            "parent moved under a new field" => $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 11 0 R]")}
                10: << /T (Client) /Kids [6 0 R] /Parent 11 0 R >>
                11: << /T (Group) /Kids [10 0 R] >>
                """,
            "parent removed from the form" => $"1: {SignedHistory.Catalog(fields: "[4 0 R]")}",
            _ => "12: [6 0 R]",
        };

        var changes = Classify(SignedHistory.Update(signed, objects));

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        changes.Changes.Should().Contain(change => change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Theory]
    [InlineData("/Action /Include /Fields [(Client.Name)]", "Client.Address", false)]
    [InlineData("/Action /Include /Fields [(ClientX.Name)]", "Client", false)]
    [InlineData("/Action /Include /Fields [(Client.Name.First)]", "Client", true)]
    [InlineData("/Action /Exclude /Fields [(Client.Name)]", "Client", true)]
    [InlineData("/Action /Exclude /Fields [(Client)]", "Client.Address", false)]
    [InlineData("/Action /Include /Fields [(Client-A.X) (Client.Name.First) (Client!)]", "Client", true)]
    [InlineData("/Action /Include /Fields [(Client-A.X) (Client!.Y)]", "Client", false)]
    public void A_field_is_locked_by_a_name_it_starts_up_to_a_period_alone(string fieldLock, string filled, bool locked)
    {
        // Fields Client, Client.Name and Client.Address: the fill of one is the lock's where a lock names it, a field above
        // it — under /Include, a name that starts with it and a period —, or, under /Exclude, any field it does not exclude.
        var signed = SignedHistory.Signed(
            fieldLock: fieldLock,
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 10 0 R]")}
                6: {SignedHistory.TextField("/Parent 10 0 R")}
                10: << /T (Client) /Kids [6 0 R 11 0 R] >>
                11: << /FT /Tx /T (Address) /Type /Annot /Subtype /Widget /Rect [10 40 200 60] /P 3 0 R /Parent 10 0 R >>
                """);
        var objects = filled == "Client"
            ? "10: << /T (Client) /Kids [6 0 R 11 0 R] /V (Changed) >>"
            : "11: << /FT /Tx /T (Address) /Type /Annot /Subtype /Widget /Rect [10 40 200 60] /P 3 0 R /Parent 10 0 R /V (Ada) >>";

        var changes = Classify(SignedHistory.Update(signed, objects));

        changes.Changes.Any(change => change.BrokenPermission == PdfSignaturePermissionKind.FieldLock).Should().Be(locked, Describe(changes));
    }

    [Fact]
    public void A_lock_naming_a_long_run_of_periods_is_read_in_time_and_memory_its_length_holds()
    {
        // A name of 200,000 characters, a period every other one: a field above it is looked up without making the names of
        // the fields above, which would weigh the square of its length.
        var name = string.Concat(Enumerable.Repeat("a.", 100_000)) + "b";
        var signed = SignedHistory.Signed(fieldLock: $"/Action /Include /Fields [({name})]");
        var bytes = SignedHistory.Update(signed, $"6: {SignedHistory.TextField("/V (Ada)")}");
        var before = GC.GetAllocatedBytesForCurrentThread();

        var changes = Classify(bytes);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(64L * 1024 * 1024);
        changes.Changes.Should().OnlyContain(change => change.BrokenPermission == null, Describe(changes));
    }

    [Theory]
    [InlineData("(A)", 12, true)]
    [InlineData("(A)", 13, true)]
    [InlineData("(C)", 12, false)]
    [InlineData("(B)", 12, true)]
    public void An_appearance_two_fields_share_is_the_lock_of_either(string locked, int changed, bool forbidden)
    {
        // Checkboxes B, met first, and A share their /Yes appearance, stream 12, which draws stream 13: rewriting either
        // changes A's appearance as much as B's (#767).
        var signed = SignedHistory.Signed(
            fieldLock: $"/Action /Include /Fields [{locked}]",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 11 0 R 10 0 R]")}
                10: {Checkbox("A", 70)}
                11: {Checkbox("B", 40)}
                12: {SignedHistory.Stream("q /X Do Q", "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources << /XObject << /X 13 0 R >> >>")}
                13: {SignedHistory.Stream("0 0 10 10 re f", "/Type /XObject /Subtype /Form /BBox [0 0 10 10]")}
                """);

        var changes = Classify(SignedHistory.Update(signed, $"{changed}: {SignedHistory.Stream("0 0 1 rg 0 0 10 10 re f", "/Type /XObject /Subtype /Form /BBox [0 0 10 10]")}"));

        changes.Changes.Any(change => change.BrokenPermission == PdfSignaturePermissionKind.FieldLock).Should().Be(forbidden, Describe(changes));
    }

    [Fact]
    public void An_appearance_naming_object_zero_is_passed_over()
    {
        // Object 0 is never an object (ISO 32000-2, 7.5.4): the walk enters nothing for it, and the fill is judged as any.
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 10 0 R]")}
                10: {Checkbox("A", 70).Replace("/Yes 12 0 R", "/Yes 0 0 R", StringComparison.Ordinal)}
                """);

        var changes = Classify(SignedHistory.Update(signed, $"6: {SignedHistory.TextField("/V (Ada)")}"));

        changes.Changes.Should().OnlyContain(change => change.BrokenPermission == null, Describe(changes));
    }

    [Theory]
    [InlineData("widget kid")]
    [InlineData("shared appearance dictionary")]
    public void A_locked_fields_appearance_is_followed_through_its_widgets_and_appearance_dictionaries(string shape)
    {
        // A, locked, draws stream 12 through a widget kid without /T, or through an /AP dictionary B, met first, names too.
        var a = shape == "widget kid"
            ? """
                10: << /FT /Btn /T (A) /Kids [16 0 R] >>
                16: << /Type /Annot /Subtype /Widget /Rect [10 70 20 80] /P 3 0 R /Parent 10 0 R /AS /Off /AP << /N << /Yes 12 0 R >> >> >>
                """
            : $"""
                10: {Checkbox("A", 70).Replace("/AP << /N << /Yes 12 0 R >> >>", "/AP 17 0 R", StringComparison.Ordinal)}
                17: << /N << /Yes 12 0 R >> >>
                """;
        var b = shape == "widget kid" ? Checkbox("B", 40) : Checkbox("B", 40).Replace("/AP << /N << /Yes 12 0 R >> >>", "/AP 17 0 R", StringComparison.Ordinal);
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 11 0 R 10 0 R]")}
                {a.Trim()}
                11: {b}
                12: {SignedHistory.Stream("0 0 10 10 re f", "/Type /XObject /Subtype /Form /BBox [0 0 10 10]")}
                """);

        var changes = Classify(SignedHistory.Update(signed, $"12: {SignedHistory.Stream("0 0 1 rg 0 0 10 10 re f", "/Type /XObject /Subtype /Form /BBox [0 0 10 10]")}"));

        changes.Changes.Should().Contain(change => change.Id.Number == 12 && change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Theory]
    [InlineData("(Name)", false)]
    [InlineData("(Box33)", true)]
    public void A_part_many_fields_share_is_the_lock_of_a_locked_one_alone(string locked, bool forbidden)
    {
        // Five checkboxes share one appearance drawing six forms; a lock on the text field Name reaches none of them, a lock
        // on Box33 reaches all: rewriting a form is the lock's only where a locked field's appearance draws it (#767).
        var forms = string.Concat(Enumerable.Range(20, 6).Select(number => $"/X{number} {number} 0 R "));
        var objects = new StringBuilder();
        objects.Append(System.Globalization.CultureInfo.InvariantCulture, $"1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 30 0 R 31 0 R 32 0 R 33 0 R 34 0 R]")}\n");

        for (var field = 30; field < 35; field++)
        {
            objects.Append(System.Globalization.CultureInfo.InvariantCulture, $"{field}: {Checkbox($"Box{field}", 10 + field).Replace("12 0 R", "19 0 R", StringComparison.Ordinal)}\n");
        }

        objects.Append(System.Globalization.CultureInfo.InvariantCulture, $"19: {SignedHistory.Stream("q Q", $"/Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources << /XObject << {forms}>> >>")}\n");

        for (var form = 20; form < 26; form++)
        {
            objects.Append(System.Globalization.CultureInfo.InvariantCulture, $"{form}: {SignedHistory.Stream("q Q", "/Type /XObject /Subtype /Form /BBox [0 0 10 10]")}\n");
        }

        var signed = SignedHistory.Signed(fieldLock: $"/Action /Include /Fields [{locked}]", extraObjects: objects.ToString());

        var changes = Classify(SignedHistory.Update(signed, $"25: {SignedHistory.Stream("0 0 1 rg", "/Type /XObject /Subtype /Form /BBox [0 0 10 10]")}"));

        changes.Changes.Any(change => change.BrokenPermission == PdfSignaturePermissionKind.FieldLock).Should().Be(forbidden, Describe(changes));
    }

    [Fact]
    public void An_appearance_an_annotation_reaches_first_is_still_the_lock_of_the_field_that_shares_it()
    {
        // A stamp on the page and the locked checkbox A each draw form 13 from their own appearance: the stamp's parts, pushed
        // after the form's, are walked first, and 13 is entered as the stamp's; a change to it is still A's lock's (#767).
        const string Form = "/Type /XObject /Subtype /Form /BBox [0 0 10 10]";
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            page: SignedHistory.Page("[4 0 R 6 0 R 10 0 R 14 0 R]"),
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 10 0 R]")}
                10: {Checkbox("A", 70)}
                12: {SignedHistory.Stream("q /X Do Q", Form + " /Resources << /XObject << /X 13 0 R >> >>")}
                13: {SignedHistory.Stream("0 0 10 10 re f", Form)}
                14: << /Type /Annot /Subtype /Stamp /Rect [100 100 110 110] /P 3 0 R /AP << /N 15 0 R >> >>
                15: {SignedHistory.Stream("q /X Do Q", Form + " /Resources << /XObject << /X 13 0 R >> >>")}
                """);

        var changes = Classify(SignedHistory.Update(signed, $"13: {SignedHistory.Stream("0 0 1 rg 0 0 10 10 re f", Form)}"));

        changes.Changes.Should().Contain(change => change.Id.Number == 13 && change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Theory]
    [InlineData("rewritten")]
    [InlineData("freed")]
    public void An_appearance_a_locked_field_shared_before_the_update_took_it_away_is_still_its_lock(string edit)
    {
        // Checkboxes B, met first, and A, locked, share stream 12 as signed; the update points A at a new stream 14 and
        // rewrites or frees 12: the signed revision alone has A's appearance reach 12, and the change is A's lock's (#767).
        const string Form = "/Type /XObject /Subtype /Form /BBox [0 0 10 10]";
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 11 0 R 10 0 R]")}
                10: {Checkbox("A", 70)}
                11: {Checkbox("B", 40)}
                12: {SignedHistory.Stream("0 0 10 10 re f", Form)}
                """);
        var objects = $"""
            10: {Checkbox("A", 70).Replace("12 0 R", "14 0 R", StringComparison.Ordinal)}
            14: {SignedHistory.Stream("0 0 10 10 re f", Form)}
            """;
        var changes = edit == "freed"
            ? Classify(SignedHistory.Update(signed, objects, freed: [12]))
            : Classify(SignedHistory.Update(signed, $"{objects}\n12: {SignedHistory.Stream("0 0 1 rg 0 0 10 10 re f", Form)}"));

        changes.Changes.Should().Contain(change => change.Id.Number == 12 && change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Fact]
    public void A_part_an_update_adds_to_an_appearance_a_locked_field_shares_is_its_lock()
    {
        // Checkboxes B, met first, and A, locked, share stream 12; the update makes 12 draw a new form 20, entered as B's part:
        // the newest revision alone has A's appearance reach 20, and adding it is A's lock's (#767).
        const string Form = "/Type /XObject /Subtype /Form /BBox [0 0 10 10]";
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 11 0 R 10 0 R]")}
                10: {Checkbox("A", 70)}
                11: {Checkbox("B", 40)}
                12: {SignedHistory.Stream("0 0 10 10 re f", Form)}
                """);

        var changes = Classify(SignedHistory.Update(signed, $"""
            12: {SignedHistory.Stream("q /X Do Q", Form + " /Resources << /XObject << /X 20 0 R >> >>")}
            20: {SignedHistory.Stream("0 0 1 rg 0 0 10 10 re f", Form)}
            """));

        changes.Changes.Should().Contain(change => change.Id.Number == 20 && change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Fact]
    public void A_part_below_an_appearance_an_annotation_reaches_first_is_still_the_lock_of_the_field_that_shares_it()
    {
        // A stamp and the locked checkbox A each draw form 13, which draws form 16: the stamp's parts are walked first, so 13
        // and 16 are entered as the stamp's; a change to 16 is still A's lock's, reached through 13 (#767).
        const string Form = "/Type /XObject /Subtype /Form /BBox [0 0 10 10]";
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            page: SignedHistory.Page("[4 0 R 6 0 R 10 0 R 14 0 R]"),
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 10 0 R]")}
                10: {Checkbox("A", 70)}
                12: {SignedHistory.Stream("q /X Do Q", Form + " /Resources << /XObject << /X 13 0 R >> >>")}
                13: {SignedHistory.Stream("q /Y Do Q", Form + " /Resources << /XObject << /Y 16 0 R >> >>")}
                14: << /Type /Annot /Subtype /Stamp /Rect [100 100 110 110] /P 3 0 R /AP << /N 15 0 R >> >>
                15: {SignedHistory.Stream("q /X Do Q", Form + " /Resources << /XObject << /X 13 0 R >> >>")}
                16: {SignedHistory.Stream("0 0 10 10 re f", Form)}
                """);

        var changes = Classify(SignedHistory.Update(signed, $"16: {SignedHistory.Stream("0 0 1 rg 0 0 10 10 re f", Form)}"));

        changes.Changes.Should().Contain(change => change.Id.Number == 16 && change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Fact]
    public void An_appearance_numbered_one_two_fields_share_is_the_lock_of_either()
    {
        // The catalog is object 50, so the /Yes appearance B, met first, and the locked A share can be object 1; it draws form
        // 13, and a change to 13 is A's lock's, reached through 1 (#767).
        const string Form = "/Type /XObject /Subtype /Form /BBox [0 0 10 10]";
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            root: "50 0 R",
            extraObjects: $"""
                50: {SignedHistory.Catalog(fields: "[4 0 R 11 0 R 10 0 R]")}
                1: {SignedHistory.Stream("q /X Do Q", Form + " /Resources << /XObject << /X 13 0 R >> >>")}
                10: {Checkbox("A", 70).Replace("12 0 R", "1 0 R", StringComparison.Ordinal)}
                11: {Checkbox("B", 40).Replace("12 0 R", "1 0 R", StringComparison.Ordinal)}
                13: {SignedHistory.Stream("0 0 10 10 re f", Form)}
                """);

        var changes = Classify(SignedHistory.Update(signed, $"13: {SignedHistory.Stream("0 0 1 rg 0 0 10 10 re f", Form)}", root: "50 0 R"));

        changes.Changes.Should().Contain(change => change.Id.Number == 13 && change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Fact]
    public void An_appearance_part_two_fields_share_through_an_array_is_the_lock_of_either()
    {
        // Checkboxes B, met first, and A, locked, share stream 12, whose /AF array names file specification 13: rewriting 13
        // changes what A's appearance carries as much as B's (#767).
        const string Form = "/Type /XObject /Subtype /Form /BBox [0 0 10 10]";
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 11 0 R 10 0 R]")}
                10: {Checkbox("A", 70)}
                11: {Checkbox("B", 40)}
                12: {SignedHistory.Stream("0 0 10 10 re f", Form + " /AF [13 0 R]")}
                13: << /Type /Filespec /F (a.txt) /AFRelationship /Source >>
                """);

        var changes = Classify(SignedHistory.Update(signed, "13: << /Type /Filespec /F (b.txt) /AFRelationship /Source >>"));

        changes.Changes.Should().Contain(change => change.Id.Number == 13 && change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Fact]
    public void An_annotation_a_locked_fields_appearance_names_carries_the_lock_to_its_own_appearance()
    {
        // The locked checkbox A's appearance, stream 12, names the stamp 14, whose appearance 15 the page draws too: 15, page
        // content rewritten, is reached from A's appearance through the stamp, and the change is A's lock's (#767).
        const string Form = "/Type /XObject /Subtype /Form /BBox [0 0 10 10]";
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            page: "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 7 0 R /Resources << /Font << /F1 8 0 R >> /XObject << /S 15 0 R >> >> /Annots [4 0 R 6 0 R 10 0 R 14 0 R] >>",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 10 0 R]")}
                10: {Checkbox("A", 70)}
                12: {SignedHistory.Stream("0 0 10 10 re f", Form + " /Annotation 14 0 R")}
                14: << /Type /Annot /Subtype /Stamp /Rect [100 100 110 110] /P 3 0 R /AP << /N 15 0 R >> >>
                15: {SignedHistory.Stream("0 0 10 10 re f", Form)}
                """);

        var changes = Classify(SignedHistory.Update(signed, $"15: {SignedHistory.Stream("0 0 1 rg 0 0 10 10 re f", Form)}"));

        changes.Changes.Should().Contain(change => change.Id.Number == 15 && change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Fact]
    public void A_part_the_first_field_met_shares_with_an_annotation_reached_first_is_its_lock()
    {
        // The locked checkbox A is the first field the form lists, and so the first the walk meets; it and a stamp draw form
        // 13, which the stamp's parts, walked first, enter: a change to 13 is still A's lock's (#767).
        const string Form = "/Type /XObject /Subtype /Form /BBox [0 0 10 10]";
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            page: SignedHistory.Page("[10 0 R 4 0 R 6 0 R 14 0 R]"),
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[10 0 R 4 0 R 6 0 R]")}
                10: {Checkbox("A", 70)}
                12: {SignedHistory.Stream("q /X Do Q", Form + " /Resources << /XObject << /X 13 0 R >> >>")}
                13: {SignedHistory.Stream("0 0 10 10 re f", Form)}
                14: << /Type /Annot /Subtype /Stamp /Rect [100 100 110 110] /P 3 0 R /AP << /N 15 0 R >> >>
                15: {SignedHistory.Stream("q /X Do Q", Form + " /Resources << /XObject << /X 13 0 R >> >>")}
                """);

        var changes = Classify(SignedHistory.Update(signed, $"13: {SignedHistory.Stream("0 0 1 rg 0 0 10 10 re f", Form)}"));

        changes.Changes.Should().Contain(change => change.Id.Number == 13 && change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Fact]
    public void A_field_entry_that_is_no_dictionary_but_a_locked_appearance_draws_is_passed_over_as_a_field()
    {
        // The form lists stream 13 as a field, which the locked checkbox A's appearance also draws: 13 is no field, nothing is
        // named after it, and a change to it is A's lock's, reached through A's appearance (#767).
        const string Form = "/Type /XObject /Subtype /Form /BBox [0 0 10 10]";
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 10 0 R 13 0 R]")}
                10: {Checkbox("A", 70)}
                12: {SignedHistory.Stream("q /X Do Q", Form + " /Resources << /XObject << /X 13 0 R >> >>")}
                13: {SignedHistory.Stream("0 0 10 10 re f", Form)}
                """);

        var changes = Classify(SignedHistory.Update(signed, $"13: {SignedHistory.Stream("0 0 1 rg 0 0 10 10 re f", Form)}"));

        changes.Changes.Should().Contain(change => change.Id.Number == 13 && change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Fact]
    public void A_classification_canceled_while_it_follows_locked_appearances_reports_no_comparison_completed()
    {
        // The token is canceled at the classification's last report before it judges, (1, 2): following the parts locked
        // fields' appearances reach checks it, and the comparison, not ended, is never reported complete.
        const string Form = "/Type /XObject /Subtype /Form /BBox [0 0 10 10]";
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 11 0 R 10 0 R]")}
                10: {Checkbox("A", 70)}
                11: {Checkbox("B", 40)}
                12: {SignedHistory.Stream("0 0 10 10 re f", Form)}
                """);
        var bytes = SignedHistory.Update(signed, $"""
            9: << /Producer (Second) >>
            12: {SignedHistory.Stream("0 0 1 rg 0 0 10 10 re f", Form)}
            """);
        using var document = new PdfReader().Open(bytes);
        var signature = document.GetSignatures(cancellationToken: Token).Single();
        using var cancellation = new CancellationTokenSource();
        var reports = new List<PdfProgress>();
        var lastBeforeJudging = new PdfProgress(PdfProgressStage.Comparing, 1, 2);
        var progress = new SynchronousProgress(report =>
        {
            reports.Add(report);

            // The revisions' comparison reports (1, 2) first, the classification next.
            if (report == lastBeforeJudging && reports.Count(seen => seen == lastBeforeJudging) == 2)
            {
                cancellation.Cancel();
            }
        });

        FluentActions.Invoking(() => document.ClassifyChanges(signature, progress, cancellation.Token)).Should().Throw<OperationCanceledException>();
        reports.Should().EndWith(lastBeforeJudging);
    }

    [Theory]
    [InlineData("a lock elsewhere, a part an unlocked field draws", true)]
    [InlineData("no lock, a part a field draws", false)]
    [InlineData("a lock, a part of /Info", false)]
    [InlineData("a lock, a part of a /DR no appearance reaches", true)]
    public void A_cancellation_at_the_classifications_last_report_is_seen_where_the_locked_parts_walk_visits_an_object(string shape, bool seen)
    {
        // The token is canceled at the classification's last report before it judges, (1, 2). With a lock in force, the walk
        // of locked appearances checks it once it visits a changed object some appearance or form resource reached; with no
        // lock, or no such object, nothing checks it after that report, and the classification completes.
        const string Form = "/Type /XObject /Subtype /Form /BBox [0 0 10 10]";
        const string Font = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>";
        var (fieldLock, extra, changed) = shape switch
        {
            "a lock elsewhere, a part an unlocked field draws" => ("/Action /Include /Fields [(Name)]", $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 11 0 R]")}
                11: {Checkbox("B", 40)}
                12: {SignedHistory.Stream("0 0 10 10 re f", Form)}
                """, $"12: {SignedHistory.Stream("0 0 1 rg", Form)}"),
            "no lock, a part a field draws" => ((string?)null, $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 11 0 R]")}
                11: {Checkbox("B", 40)}
                12: {SignedHistory.Stream("0 0 10 10 re f", Form)}
                """, $"12: {SignedHistory.Stream("0 0 1 rg", Form)}"),
            "a lock, a part of /Info" => ("/Action /Include /Fields [(Name)]", """
                9: << /Producer (First) /C 40 0 R >>
                40: << /X 41 0 R >>
                41: << /V 1 >>
                """, "41: << /V 2 >>"),
            _ => ("/Action /Include /Fields [(Name)]", """
                1: << /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 6 0 R] /SigFlags 3 /DR 42 0 R >> >>
                42: << /Font 43 0 R >>
                43: << /F1 8 0 R >>
                """, "43: << /F2 8 0 R >>"),
        };
        var signed = SignedHistory.Signed(fieldLock: fieldLock, extraObjects: extra);
        var bytes = SignedHistory.Update(signed, $"{changed}\n8: {Font}");
        using var document = new PdfReader().Open(bytes);
        var signature = document.GetSignatures(cancellationToken: Token).Single();
        using var cancellation = new CancellationTokenSource();
        var reports = new List<PdfProgress>();
        var lastBeforeJudging = new PdfProgress(PdfProgressStage.Comparing, 1, 2);
        var progress = new SynchronousProgress(report =>
        {
            reports.Add(report);

            if (report == lastBeforeJudging && reports.Count(item => item == lastBeforeJudging) == 2)
            {
                cancellation.Cancel();
            }
        });

        var classify = FluentActions.Invoking(() => document.ClassifyChanges(signature, progress, cancellation.Token));

        if (seen)
        {
            classify.Should().Throw<OperationCanceledException>();
        }
        else
        {
            classify.Should().NotThrow();
        }

        reports.Count(item => item == lastBeforeJudging).Should().Be(2);
    }

    [Theory]
    [InlineData("indirect value", PdfChangeVerdict.AllowedChanges)]
    [InlineData("font its appearance names", PdfChangeVerdict.AllowedChanges)]
    [InlineData("signature field's lock", PdfChangeVerdict.ForbiddenChanges)]
    [InlineData("action a link also runs", PdfChangeVerdict.ForbiddenChanges)]
    [InlineData("font the page draws", PdfChangeVerdict.ForbiddenChanges)]
    [InlineData("XFA template", PdfChangeVerdict.ForbiddenChanges)]
    [InlineData("font a signature's appearance shares", PdfChangeVerdict.ForbiddenChanges)]
    [InlineData("font a stamp's appearance shares", PdfChangeVerdict.ForbiddenChanges)]
    public void A_fields_part_rewritten_in_place_is_a_fill_under_a_certification_that_allows_filling(string part, PdfChangeVerdict verdict)
    {
        // Certification P=2. Text field 6 holds an indirect /V, 20, and an appearance, 21, naming font 22; signature field 4
        // locks through an indirect /Lock, 23. A fill may rewrite the value or the font in place; nothing fills a lock (#772).
        const string Form = "/Type /XObject /Subtype /Form /BBox [0 0 10 10]";
        var signed = SignedHistory.Signed(
            "2",
            extraObjects: $"""
                4: << /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 5 0 R /Lock 23 0 R >>
                6: {SignedHistory.TextField("/V 20 0 R /AP << /N 21 0 R >>")}
                20: (Ada)
                21: {SignedHistory.Stream("BT /F1 10 Tf ET", Form + " /Resources << /Font << /F1 22 0 R >> >>")}
                22: << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>
                23: << /Type /SigFieldLock /Action /Include /Fields [(Other)] >>
                {PartExtras(part)}
                """);
        var objects = part switch
        {
            "indirect value" => "20: (Grace)",
            "font its appearance names" => "22: << /Type /Font /Subtype /Type1 /BaseFont /Courier >>",
            "action a link also runs" => "51: << /S /URI /URI (https://example.org/other) >>",
            "font the page draws" => "8: << /Type /Font /Subtype /Type1 /BaseFont /Courier >>",
            "XFA template" => $"30: {SignedHistory.Stream("<template>changed</template>")}",
            "font a signature's appearance shares" or "font a stamp's appearance shares" => "22: << /Type /Font /Subtype /Type1 /BaseFont /Courier >>",
            _ => "23: << /Type /SigFieldLock /Action /Include /Fields [(Elsewhere)] >>",
        };

        var changes = Classify(SignedHistory.Update(signed, objects));

        changes.Verdict.Should().Be(verdict, Describe(changes));
    }

    /// <summary>
    /// What a shape of <see cref="A_fields_part_rewritten_in_place_is_a_fill_under_a_certification_that_allows_filling"/> adds
    /// to the signed revision: a link whose action the field's appearance names too, an appearance naming the page's font, or
    /// an XFA form whose template is a packet of no field.
    /// </summary>
    private static string PartExtras(string part) => part switch
    {
        "action a link also runs" => $"""
            3: {SignedHistory.Page("[4 0 R 6 0 R 50 0 R]")}
            21: {SignedHistory.Stream("BT /F1 10 Tf ET", "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources << /Font << /F1 22 0 R >> >> /X 51 0 R")}
            50: << /Type /Annot /Subtype /Link /Rect [300 300 400 320] /P 3 0 R /A 51 0 R >>
            51: << /S /URI /URI (https://example.org/) >>
            """,
        "font the page draws" => $"21: {SignedHistory.Stream("BT /F1 10 Tf ET", "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources << /Font << /F1 8 0 R >> >>")}",
        "XFA template" => $"""
            1: << /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 6 0 R] /SigFlags 3 /XFA [(template) 30 0 R (datasets) 31 0 R] >> /Perms << /DocMDP 5 0 R >> >>
            30: {SignedHistory.Stream("<template/>")}
            31: {SignedHistory.Stream("<datasets/>")}
            """,
        "font a signature's appearance shares" => $"""
            4: << /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 50 20] /P 3 0 R /V 5 0 R /Lock 23 0 R /AP << /N 52 0 R >> >>
            52: {SignedHistory.Stream("BT /F1 10 Tf ET", "/Type /XObject /Subtype /Form /BBox [0 0 50 20] /Resources << /Font << /F1 22 0 R >> >>")}
            """,
        "font a stamp's appearance shares" => $"""
            3: {SignedHistory.Page("[4 0 R 6 0 R 53 0 R]")}
            53: << /Type /Annot /Subtype /Stamp /Rect [300 300 350 320] /P 3 0 R /AP << /N 54 0 R >> >>
            54: {SignedHistory.Stream("BT /F1 10 Tf ET", "/Type /XObject /Subtype /Form /BBox [0 0 50 20] /Resources << /Font << /F1 22 0 R >> >>")}
            """,
        _ => string.Empty,
    };

    [Fact]
    public void An_xfa_forms_datasets_rewritten_through_an_indirect_array_is_a_fill()
    {
        // /XFA names an array written apart, object 32; rewriting its datasets packet is filling the form, which the
        // certification's P=2 allows, as it is with the array written direct.
        var signed = SignedHistory.Signed(
            "2",
            extraObjects: $"""
                1: << /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 6 0 R] /SigFlags 3 /XFA 32 0 R >> /Perms << /DocMDP 5 0 R >> >>
                30: {SignedHistory.Stream("<template/>")}
                31: {SignedHistory.Stream("<datasets/>")}
                32: [(template) 30 0 R (datasets) 31 0 R]
                """);

        var changes = Classify(SignedHistory.Update(signed, $"31: {SignedHistory.Stream("<datasets>Ada</datasets>")}"));

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
    }

    [Fact]
    public void A_fields_part_the_signed_pages_reach_through_the_field_itself_is_page_content()
    {
        // The page's resources name text field 6, whose indirect /V, 20, the page's drawing thus reaches: rewriting it is
        // rewriting page content, however the form alone reaches it otherwise.
        var signed = SignedHistory.Signed(
            "2",
            page: "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 7 0 R /Resources << /Font << /F1 8 0 R >> /XObject << /W 6 0 R >> >> /Annots [4 0 R 6 0 R] >>",
            extraObjects: $"""
                6: {SignedHistory.TextField("/V 20 0 R")}
                20: (Ada)
                """);

        var changes = Classify(SignedHistory.Update(signed, "20: (Grace)"));

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 20).Should().Be(PdfChangeClass.Other);
    }

    [Fact]
    public void A_part_of_the_first_field_the_form_lists_rewritten_in_place_is_a_fill()
    {
        // Text field 6, listed before signature field 4, is the first field the walk meets; the page lists its widget too.
        var signed = SignedHistory.Signed(
            "2",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[6 0 R 4 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}
                6: {SignedHistory.TextField("/V 20 0 R")}
                20: (Ada)
                """);

        var changes = Classify(SignedHistory.Update(signed, "20: (Grace)"));

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        changes.Changes.Should().Contain(change => change.Id.Number == 20 && change.Class == PdfChangeClass.FormFill && change.FieldName == "Name", Describe(changes));
    }

    [Fact]
    public void The_lock_of_a_signature_field_no_page_lists_rewritten_in_place_is_another_change()
    {
        // Signature field 4 is held by the form alone, its widget on no page's /Annots: nothing but the form reaches its lock,
        // 23, which no fill writes all the same.
        var signed = SignedHistory.Signed(
            "2",
            page: SignedHistory.Page("[6 0 R]"),
            extraObjects: """
                4: << /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 5 0 R /Lock 23 0 R >>
                23: << /Type /SigFieldLock /Action /Include /Fields [(Other)] >>
                """);

        var changes = Classify(SignedHistory.Update(signed, "23: << /Type /SigFieldLock /Action /Include /Fields [(Elsewhere)] >>"));

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 23).Should().Be(PdfChangeClass.Other);
    }

    [Fact]
    public void A_fields_part_rewritten_in_place_is_reported_under_the_fields_name_a_fill_or_not()
    {
        // No lock is in force: text field 6's value, 20, is a fill of Name; signature field 4's lock, 23, another change of
        // Signature1.
        var signed = SignedHistory.Signed(
            extraObjects: """
                4: << /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 5 0 R /Lock 23 0 R >>
                6: << /FT /Tx /T (Name) /Type /Annot /Subtype /Widget /Rect [10 10 200 30] /P 3 0 R /V 20 0 R >>
                20: (Ada)
                23: << /Type /SigFieldLock /Action /Include /Fields [(Name)] >>
                """);

        var changes = Classify(SignedHistory.Update(signed, """
            20: (Grace)
            23: << /Type /SigFieldLock /Action /Include /Fields [(Elsewhere)] >>
            """));

        changes.Changes.Should().Contain(change => change.Id.Number == 20 && change.Class == PdfChangeClass.FormFill && change.FieldName == "Name", Describe(changes));
        changes.Changes.Should().Contain(change => change.Id.Number == 23 && change.Class == PdfChangeClass.Other && change.FieldName == "Signature1", Describe(changes));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_font_a_fields_appearance_shares_with_the_forms_default_resources_rewritten_in_place_is_a_fill(bool catalogInTrailer)
    {
        // Font 22, which text field 6's appearance names, is a default resource of the form too: the form alone reaches it,
        // whether the catalog is object 1, which the signature's /Data names, or written direct in the trailer.
        const string Catalog = "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 6 0 R] /SigFlags 3 /DR << /Font << /F1 22 0 R >> >> >> /Perms << /DocMDP 5 0 R >> >>";
        var objects = $"""
            6: {SignedHistory.TextField("/AP << /N 21 0 R >>")}
            21: {SignedHistory.Stream("BT /F1 10 Tf ET", "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources << /Font << /F1 22 0 R >> >>")}
            22: << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>
            """;
        var signed = catalogInTrailer
            ? SignedHistory.Signed("2", root: Catalog, extraObjects: objects)
            : SignedHistory.Signed("2", extraObjects: $"1: {Catalog}\n{objects}");

        var changes = Classify(SignedHistory.Update(signed, "22: << /Type /Font /Subtype /Type1 /BaseFont /Courier >>", root: catalogInTrailer ? Catalog : "1 0 R"));

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 22).Should().Be(PdfChangeClass.FormFill);
    }

    [Fact]
    public void A_fields_value_the_information_dictionary_names_too_rewritten_in_place_is_another_change()
    {
        var signed = SignedHistory.Signed(
            "2",
            extraObjects: $"""
                6: {SignedHistory.TextField("/V 20 0 R")}
                9: << /Producer (First) /Custom 20 0 R >>
                20: (Ada)
                """);

        var changes = Classify(SignedHistory.Update(signed, "20: (Grace)"));

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 20).Should().Be(PdfChangeClass.Other);
    }

    [Fact]
    public void What_the_signed_revision_reaches_outside_the_form_is_walked_once_however_many_field_parts_are_rewritten()
    {
        const int Extra = 500;

        // Two values rewritten in place ask twice whether the signed revision reaches them outside the form; the objects only
        // the catalog's /Custom reaches are entered by that walk alone.
        static byte[] File(int extra)
        {
            var custom = string.Join(' ', Enumerable.Range(0, extra).Select(index => $"{300 + index} 0 R"));
            var customObjects = string.Concat(Enumerable.Range(0, extra).Select(index => $"\n{300 + index}: << /N {index} >>"));
            var signed = SignedHistory.Signed(extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 10 0 R]", entries: $"/Custom [{custom}] ")}
                6: {SignedHistory.TextField("/V 20 0 R")}
                10: << /FT /Tx /T (Other) /V 21 0 R >>
                20: (a)
                21: (b){customObjects}
                """);
            return SignedHistory.Update(signed, "20: (x)\n21: (y)");
        }

        var walked = ChecksOf(File(Extra)) - ChecksOf(File(0));

        walked.Should().BeGreaterThanOrEqualTo(Extra).And.BeLessThan(2 * Extra);
    }

    [Fact]
    public void A_part_an_open_action_reaches_through_a_fields_part_rewritten_in_place_is_another_change()
    {
        // Text field 6's appearance, 21, names action 51, which the catalog's /OpenAction runs too; 51 names action 55, which
        // rewriting changes what the document does on opening.
        var signed = SignedHistory.Signed(
            "2",
            extraObjects: $"""
                1: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /OpenAction 51 0 R ")}
                6: {SignedHistory.TextField("/AP << /N 21 0 R >>")}
                21: {SignedHistory.Stream("0 0 10 10 re f", "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /X 51 0 R")}
                51: << /S /URI /URI (https://example.org/) /Next 55 0 R >>
                55: << /S /URI /URI (https://example.org/next) >>
                """);

        var changes = Classify(SignedHistory.Update(signed, "55: << /S /URI /URI (https://example.org/other) >>"));

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 55).Should().Be(PdfChangeClass.Other);
    }

    [Fact]
    public void A_field_entry_that_is_no_dictionary_reached_outside_the_form_leaves_a_fields_part_a_fill()
    {
        // The form lists integer 30 as a field, which /Info names too: it is no field, and rewriting text field 6's value
        // is still a fill.
        var signed = SignedHistory.Signed(
            "2",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 30 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}
                6: {SignedHistory.TextField("/V 20 0 R")}
                9: << /Producer (First) /Custom 30 0 R >>
                20: (Ada)
                30: 7
                """);

        var changes = Classify(SignedHistory.Update(signed, "20: (Grace)"));

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 20).Should().Be(PdfChangeClass.FormFill);
    }

    [Fact]
    public void An_object_put_to_use_as_a_fields_value_is_named_after_no_field()
    {
        // Object 30, reached from /Info alone when signed, becomes text field 6's value: put to another use, it is another
        // change of no field; the field that now names it is reported under its name.
        var signed = SignedHistory.Signed(extraObjects: """
            9: << /Producer (First) /Custom 30 0 R >>
            30: (Old)
            """);

        var changes = Classify(SignedHistory.Update(signed, $"""
            6: {SignedHistory.TextField("/V 30 0 R")}
            30: (New)
            """));

        changes.Changes.Should().Contain(change => change.Id.Number == 30 && change.Class == PdfChangeClass.Other && change.FieldName == null, Describe(changes));
        changes.Changes.Should().Contain(change => change.Id.Number == 6 && change.FieldName == "Name", Describe(changes));
    }

    [Fact]
    public void An_object_put_to_use_as_the_first_field_under_a_locked_name_is_the_locks()
    {
        // As An_object_put_to_use_as_a_field_under_a_locked_name_is_the_locks, field A listed first in the newest form (#777).
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            extraObjects: """
                9: << /Producer (First) /Custom 30 0 R >>
                30: << /Note (unused) >>
                """);

        var changes = Classify(SignedHistory.Update(signed, $"""
            1: {SignedHistory.Catalog(fields: "[30 0 R 4 0 R 6 0 R]")}
            30: << /FT /Tx /T (A) /Type /Annot /Subtype /Widget /Rect [10 70 200 90] /P 3 0 R >>
            """));

        changes.Changes.Should().Contain(change => change.Id.Number == 30 && change.BrokenPermission == PdfSignaturePermissionKind.FieldLock && change.FieldName == "A", Describe(changes));
    }

    [Theory]
    [InlineData("/Lock")]
    [InlineData("/SV")]
    public void A_lock_or_seed_values_two_fields_share_is_the_lock_of_the_locked_one(string key)
    {
        // A, locked, and B, met first, share dictionary 20 under the key (#773).
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 10 0 R 11 0 R]")}
                10: << /FT /Tx /T (A) /Type /Annot /Subtype /Widget /Rect [10 70 200 90] /P 3 0 R {key} 20 0 R >>
                11: << /FT /Tx /T (B) /Type /Annot /Subtype /Widget /Rect [10 40 200 60] /P 3 0 R {key} 20 0 R >>
                20: << /Shared true >>
                """);

        var changes = Classify(SignedHistory.Update(signed, "20: << /Shared false >>"));

        changes.Changes.Should().Contain(change => change.Id.Number == 20 && change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Theory]
    [InlineData("packets")]
    [InlineData("stream")]
    public void An_xfa_entry_the_signed_revision_named_and_an_update_first_defines_is_a_fill(string shape)
    {
        // The signed form's /XFA names object 32, which the signed revision does not define; an update defines it, an array
        // of packets or a single stream, which certification P=2 allows as it allows a packet added.
        var signed = SignedHistory.Signed(
            "2",
            extraObjects: $"""
                1: << /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 6 0 R] /SigFlags 3 /XFA 32 0 R >> /Perms << /DocMDP 5 0 R >> >>
                31: {SignedHistory.Stream("<datasets/>")}
                """);

        var body = shape == "packets" ? "[(datasets) 31 0 R]" : SignedHistory.Stream("<xdp:xdp/>");

        var changes = Classify(SignedHistory.Update(signed, $"32: {body}"));

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 32).Should().Be(PdfChangeClass.FormFill);
    }

    [Fact]
    public void An_xfa_arrays_unpaired_last_entry_an_update_first_defines_is_another_change()
    {
        // The signed form's /XFA array ends on object 33, a stream with no packet name before it, which the signed revision
        // does not define: no packet of the form, its first definition is another change.
        var signed = SignedHistory.Signed(
            "2",
            extraObjects: $"""
                1: << /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 6 0 R] /SigFlags 3 /XFA [(datasets) 31 0 R 33 0 R] >> /Perms << /DocMDP 5 0 R >> >>
                31: {SignedHistory.Stream("<datasets/>")}
                """);

        var changes = Classify(SignedHistory.Update(signed, $"33: {SignedHistory.Stream("<template/>")}"));

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 33).Should().Be(PdfChangeClass.Other);
    }

    [Theory]
    [InlineData("value both fields name")]
    [InlineData("form a locked value draws")]
    public void A_part_a_locked_fields_value_shares_with_another_field_is_the_locks(string shape)
    {
        // A, locked, and B, met first, share value 20; or A's value, stream 20, names form 13 that B's appearance draws (#773).
        const string Form = "/Type /XObject /Subtype /Form /BBox [0 0 10 10]";
        var shared = shape == "value both fields name";
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            extraObjects: shared
                ? $"""
                    1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 10 0 R 11 0 R]")}
                    10: << /FT /Tx /T (A) /Type /Annot /Subtype /Widget /Rect [10 70 200 90] /P 3 0 R /V 20 0 R >>
                    11: << /FT /Tx /T (B) /Type /Annot /Subtype /Widget /Rect [10 40 200 60] /P 3 0 R /V 20 0 R >>
                    20: (Shared)
                    """
                : $"""
                    1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 10 0 R 11 0 R]")}
                    10: << /FT /Tx /T (A) /Type /Annot /Subtype /Widget /Rect [10 70 200 90] /P 3 0 R /V 20 0 R >>
                    11: << /FT /Tx /T (B) /Type /Annot /Subtype /Widget /Rect [10 40 200 60] /P 3 0 R /AP << /N 24 0 R >> >>
                    13: {SignedHistory.Stream("0 0 10 10 re f", Form)}
                    20: {SignedHistory.Stream("rich", "/Ref 13 0 R")}
                    24: {SignedHistory.Stream("q /X Do Q", Form + " /Resources << /XObject << /X 13 0 R >> >>")}
                    """);
        var objects = shared ? "20: (Changed)" : $"13: {SignedHistory.Stream("0 0 1 rg", Form)}";

        var changes = Classify(SignedHistory.Update(signed, objects));

        changes.Changes.Should().Contain(change => change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Fact]
    public void An_object_put_to_use_as_a_field_under_a_locked_name_is_the_locks()
    {
        // Object 30, reached from /Info alone when signed, becomes text field A, which the lock names: its change is the
        // lock's, though the classification gives it no field, its role having changed (#777).
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(A)]",
            extraObjects: """
                9: << /Producer (First) /Custom 30 0 R >>
                30: << /Note (unused) >>
                """);

        var changes = Classify(SignedHistory.Update(signed, $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 30 0 R]")}
            30: << /FT /Tx /T (A) /Type /Annot /Subtype /Widget /Rect [10 70 200 90] /P 3 0 R >>
            """));

        changes.Changes.Should().Contain(change => change.Id.Number == 30 && change.BrokenPermission == PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Fact]
    public void A_field_moved_under_a_locked_name_is_the_locks_on_itself()
    {
        // Lock Group.Name; Name, field 6, moves under the existing Group, field 11: the moved field is named Group.Name in
        // the newest form, and its change is the lock's, as a rename into the name would be (#777).
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(Group.Name)]",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 11 0 R]")}
                11: << /T (Group) /Kids [] >>
                """);

        var changes = Classify(SignedHistory.Update(signed, $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 11 0 R]")}
            6: {SignedHistory.TextField("/Parent 11 0 R")}
            11: << /T (Group) /Kids [6 0 R] >>
            """));

        changes.Changes.Should().Contain(change => change.Id.Number == 6 && change.BrokenPermission == PdfSignaturePermissionKind.FieldLock && change.FieldName == "Group.Name", Describe(changes));
    }

    /// <summary>A checkbox named <paramref name="name"/> at height <paramref name="y"/>, its <c>/Yes</c> appearance stream 12.</summary>
    private static string Checkbox(string name, int y) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"<< /FT /Btn /T ({name}) /Type /Annot /Subtype /Widget /Rect [10 {y} 20 {y + 10}] /P 3 0 R /AS /Off /AP << /N << /Yes 12 0 R >> >> >>");

    [Fact]
    public void A_field_renamed_under_a_lock_that_names_another_breaks_nothing()
    {
        var signed = SignedHistory.Signed(fieldLock: "/Action /Include /Fields [(Elsewhere)]");

        var changes = Classify(SignedHistory.Update(signed, $"6: {SignedHistory.TextField().Replace("(Name)", "(Other)", StringComparison.Ordinal)}"));

        changes.Changes.Should().OnlyContain(change => change.BrokenPermission == null, Describe(changes));
    }

    [Theory]
    [InlineData("(Zzzz)", false)]
    [InlineData("(Zz)", false)]
    [InlineData("(Zzzz.Y)", false)]
    [InlineData("(Name.)", true)]
    [InlineData("(Aaaa) (Name.A)", true)]
    [InlineData("(Name.A) (Aaaa)", true)]
    [InlineData("(Name.A) (Namf)", true)]
    public void An_include_lock_locks_a_field_above_one_of_its_names_however_its_names_sort_around_the_fields(string names, bool locked)
    {
        // Field 6, Name, is filled: a name of the lock locks it where that name starts with Name and a period, wherever the
        // lock lists it and whatever names of the same length or of another start sort before or after it.
        var signed = SignedHistory.Signed(fieldLock: $"/Action /Include /Fields [{names}]");

        var changes = Classify(SignedHistory.Update(signed, $"6: {SignedHistory.TextField("/V (Ada)")}"));

        changes.Changes.Any(change => change.BrokenPermission == PdfSignaturePermissionKind.FieldLock).Should().Be(locked, Describe(changes));
    }

    [Fact]
    public void A_field_without_a_name_is_not_locked_by_an_include_lock()
    {
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(Name)]",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 70 0 R]")}
                70: << /FT /Tx /Type /Annot /Subtype /Widget /Rect [10 40 200 60] /P 3 0 R >>
                """);

        var changes = Classify(SignedHistory.Update(signed, "70: << /FT /Tx /Type /Annot /Subtype /Widget /Rect [10 40 200 60] /P 3 0 R /V (x) >>"));

        changes.Changes.Should().ContainSingle().Which.Should().BeEquivalentTo(new { FieldName = (string?)null, BrokenPermission = (PdfSignaturePermissionKind?)null });
    }

    [Fact]
    public void A_field_list_changed_without_a_lock_in_force_breaks_nothing()
    {
        var signed = SignedHistory.Signed(extraObjects: $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 10 0 R]")}
            6: << /Type /Annot /Subtype /Widget /Rect [10 10 200 30] /P 3 0 R /Parent 10 0 R >>
            10: << /FT /Tx /T (Client) /Kids 12 0 R >>
            12: [6 0 R 13 0 R]
            13: << /Type /Annot /Subtype /Widget /Rect [10 40 200 60] /P 3 0 R /Parent 10 0 R >>
            """);

        var changes = Classify(SignedHistory.Update(signed, "12: [6 0 R]"));

        changes.Changes.Should().ContainSingle().Which.BrokenPermission.Should().BeNull();
    }

    [Theory]
    [InlineData("(Name)", "Name")]
    [InlineData("(Name) (Other)", "Other")]
    public void A_renamed_locked_field_is_reported_under_its_newest_name_where_a_lock_names_it_and_under_its_signed_one_otherwise(string names, string reported)
    {
        var signed = SignedHistory.Signed(fieldLock: $"/Action /Include /Fields [{names}]");

        var changes = Classify(SignedHistory.Update(signed, $"6: {SignedHistory.TextField().Replace("(Name)", "(Other)", StringComparison.Ordinal)}"));

        changes.Changes.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { FieldName = reported, BrokenPermission = PdfSignaturePermissionKind.FieldLock }, Describe(changes));
    }

    [Theory]
    [InlineData("[6 0 R 4 0 R]", "[6 0 R 4 0 R]", "a locked field the form still holds, listed first")]
    [InlineData("[4 0 R 6 0 R 70 0 R]", "[4 0 R 6 0 R]", "an unlocked field taken out of the form")]
    [InlineData("[4 0 R 6 0 R << /FT /Tx /T (Direct) >>]", "[4 0 R 6 0 R << /FT /Tx /T (Direct) >>]", "a locked field written direct, which no number lists")]
    public void A_change_to_the_form_that_takes_no_locked_field_out_of_it_is_not_the_locks(string before, string after, string which)
    {
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(Name) (Direct)]",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: before)}
                70: << /FT /Tx /T (Other) /Type /Annot /Subtype /Widget /Rect [10 40 200 60] /P 3 0 R >>
                """);

        var changes = Classify(SignedHistory.Update(signed, $"1: {SignedHistory.Catalog(fields: after, entries: "/Lang (en) ")}"));

        changes.Changes.Should().OnlyContain(change => change.BrokenPermission == null, which + ": " + Describe(changes));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Taking_a_field_locked_without_a_name_out_of_a_field_no_lock_names_is_the_locks(bool indirectKids)
    {
        // Field 101's name outweighs what one object may weigh and is left out, so the lock that excludes its parent's name
        // alone locks it: the change that takes it out of field 100, or out of 100's /Kids, is the lock's, while 100 is not
        // locked itself.
        const int Bound = 4096;
        var parent = new string('p', 2000);
        var child = new string('c', 2100);
        var kids = indirectKids ? "102 0 R" : "[101 0 R]";
        var signed = SignedHistory.Signed(
            fieldLock: $"/Action /Exclude /Fields [({parent})]",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[100 0 R 4 0 R 6 0 R]")}
                100: << /T ({parent}) /Kids {kids} >>
                101: << /FT /Tx /T ({child}) /Parent 100 0 R /Type /Annot /Subtype /Widget /Rect [0 0 1 1] >>
                102: [101 0 R]
                """);
        var bytes = SignedHistory.Update(signed, indirectKids ? "102: []" : $"100: << /T ({parent}) /Kids [] >>");
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = Bound } }).Open(bytes);

        var changes = document.ClassifyChanges(document.GetSignatures(cancellationToken: Token).Single(), cancellationToken: Token);

        changes.Changes.Should().ContainSingle().Which.BrokenPermission.Should().Be(PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Fact]
    public void Taking_a_locked_field_out_of_a_field_list_written_apart_is_the_locks()
    {
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(Name)]",
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "30 0 R")}
                30: [4 0 R 6 0 R]
                """);

        var changes = Classify(SignedHistory.Update(signed, "30: [4 0 R]"));

        changes.Changes.Should().ContainSingle().Which.BrokenPermission.Should().Be(PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Fact]
    public void Taking_a_locked_field_off_its_page_is_not_the_locks_beside_taking_it_out_of_the_form()
    {
        var signed = SignedHistory.Signed(fieldLock: "/Action /Include /Fields [(Name)]");

        var changes = Classify(SignedHistory.Update(signed, $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R]")}
            3: {SignedHistory.Page("[4 0 R]")}
            """));

        changes.Changes.Single(change => change.Id.Number == 1).BrokenPermission.Should().Be(PdfSignaturePermissionKind.FieldLock, Describe(changes));
        changes.Changes.Single(change => change.Id.Number == 3).BrokenPermission.Should().BeNull(Describe(changes));
    }

    [Fact]
    public void Taking_a_locked_field_numbered_one_out_of_the_form_is_the_locks()
    {
        // The catalog is object 50, so the field can be object 1.
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(Client)]",
            root: "50 0 R",
            extraObjects: $"""
                50: {SignedHistory.Catalog(fields: "[4 0 R 1 0 R]")}
                1: << /FT /Tx /T (Client) /Type /Annot /Subtype /Widget /Rect [10 40 200 60] /P 3 0 R >>
                """);

        var changes = Classify(SignedHistory.Update(signed, $"50: {SignedHistory.Catalog(fields: "[4 0 R]")}", root: "50 0 R"));

        changes.Changes.Should().ContainSingle().Which.BrokenPermission.Should().Be(PdfSignaturePermissionKind.FieldLock, Describe(changes));
    }

    [Fact]
    public void Taking_a_locked_field_out_of_a_parent_numbered_one_leaves_a_change_to_the_catalog_beside_it_allowed()
    {
        // Field 6, Client.Name, is locked and leaves the kids of field 1, Client; the catalog, object 50, changes beside it.
        var signed = SignedHistory.Signed(
            fieldLock: "/Action /Include /Fields [(Client.Name)]",
            root: "50 0 R",
            extraObjects: $"""
                50: {SignedHistory.Catalog(fields: "[4 0 R 1 0 R]")}
                1: << /T (Client) /Kids [6 0 R] >>
                6: {SignedHistory.TextField("/Parent 1 0 R")}
                """);

        var changes = Classify(SignedHistory.Update(
            signed,
            $"""
                1: << /T (Client) /Kids [] >>
                50: {SignedHistory.Catalog(fields: "[4 0 R 1 0 R]", entries: "/Lang (en) ")}
                """,
            root: "50 0 R"));

        changes.Changes.Single(change => change.Id.Number == 1).BrokenPermission.Should().Be(PdfSignaturePermissionKind.FieldLock, Describe(changes));
        changes.Changes.Single(change => change.Id.Number == 50).BrokenPermission.Should().BeNull(Describe(changes));
    }

    [Fact]
    public void A_placeholders_lock_and_certification_level_are_not_in_force()
    {
        // Field 10 holds a signature never made, its /Contents zeros: its lock on every field and its DocMDP level 1 bind
        // nothing, and the fill the approval signature allows stays allowed (#759).
        var placeholder = SignedFiles.Dictionary(
            "<0000000000>",
            "/Reference [<< /Type /SigRef /TransformMethod /DocMDP /TransformParams << /Type /TransformParams /P 1 /V /1.2 >> >>]");
        var signed = SignedHistory.Signed(
            extraObjects: $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 10 0 R]", entries: "/Perms << /DocMDP 11 0 R >> ")}
                10: << /FT /Sig /T (Placeholder) /V 11 0 R /Lock << /Type /SigFieldLock /Action /All >> >>
                11: {placeholder.Replace(SignedFiles.RangeSlot, "[0 0 0 0]", StringComparison.Ordinal)}
                """);

        var changes = Classify(SignedHistory.Update(signed, $"6: {SignedHistory.TextField("/V (Ada)")}"), "Signature1");

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
    }

    [Fact]
    public void A_lock_set_on_a_signed_signature_field_afterwards_is_another_change()
    {
        var bytes = SignedHistory.Update(
            SignedHistory.Signed("2"),
            "4: << /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 5 0 R /Lock << /Action /All >> >>");

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 4).Should().Be(PdfChangeClass.Other);
    }

    [Fact]
    public void A_signed_signatures_widget_listed_on_a_page_afterwards_is_another_change()
    {
        var signed = SignedHistory.Signed("2", extraObjects: $"3: {SignedHistory.Page("[6 0 R]")}");

        var changes = Classify(SignedHistory.Update(signed, $"3: {SignedHistory.Page()}"));

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 3).Should().Be(PdfChangeClass.Other);
    }

    [Fact]
    public void A_signature_field_of_the_signed_revision_listed_again_in_the_form_is_another_change()
    {
        var signed = SignedHistory.Signed("2", extraObjects: $"1: {SignedHistory.Catalog(fields: "[6 0 R 70 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}\n70: << /T (Group) /Kids [4 0 R] >>");

        var changes = Classify(SignedHistory.Update(signed, $"1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 70 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}"));

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 1).Should().Be(PdfChangeClass.Other);
    }

    [Fact]
    public void An_appearance_added_to_a_signed_signature_is_another_change()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("2"), $"""
            4: << /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 5 0 R /AP << /N 45 0 R >> >>
            45: {SignedHistory.Stream("BT (Forged) Tj ET", "/Type /XObject /Subtype /Form /BBox [0 0 1 1]")}
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 45).Should().Be(PdfChangeClass.Other);
    }

    [Fact]
    public void Each_reason_not_to_classify_is_given()
    {
        // Partial: the range ends inside the first revision, which closes no revision.
        var signed = SignedHistory.Signed("1");
        var partial = SignedFiles.Cover(signed, signed.Length - 10);
        Classify(SignedHistory.Update(partial, "9: << /Producer (x) >>")).NotAnalyzedReason.Should().Be(PdfNotAnalyzedReason.NoRevisionClosed);

        // A broken chain: the index is rebuilt, the history unreliable.
        var broken = SignedHistory.Update(signed, "9: << /Producer (x) >>");
        var text = Encoding.Latin1.GetString(broken);
        var last = text.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
        var unreliable = Encoding.Latin1.GetBytes(text[..last] + "999999\n%%EOF\n");
        Classify(unreliable).NotAnalyzedReason.Should().Be(PdfNotAnalyzedReason.UnreliableHistory);
    }

    [Fact]
    public void A_signature_whose_coverage_is_undecidable_is_not_analyzed()
    {
        // A dictionary longer than an object may be: where its /Contents ends is not read, nor what the range covers.
        var bytes = SignedHistory.Update(SignedHistory.Signed("1", contents: $"<{new string('A', 2 * SignatureBytes.InitialWindow)}>"), "9: << /Producer (x) >>");
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = SignatureBytes.InitialWindow } }).Open(bytes);
        var signature = document.GetSignatures(cancellationToken: Token).Single();

        var changes = document.ClassifyChanges(signature, cancellationToken: Token);

        signature.Coverage.Should().Be(PdfSignatureCoverage.Undecidable);
        changes.NotAnalyzedReason.Should().Be(PdfNotAnalyzedReason.UndecidableCoverage);
    }

    [Fact]
    public void An_encrypted_document_is_not_analyzed()
    {
        const string File = "vendor/pikepdf/livecycle-dod-dd293-aes128-xfa.pdf";
        var entry = Corpus.Get(File);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(File));

        foreach (var signature in document.GetSignatures(cancellationToken: Token))
        {
            var changes = document.ClassifyChanges(signature, cancellationToken: Token);

            changes.Verdict.Should().Be(PdfChangeVerdict.NotAnalyzed);
            changes.NotAnalyzedReason.Should().Be(PdfNotAnalyzedReason.Encrypted);
            changes.Changes.Should().BeEmpty();
        }
    }

    [Fact]
    public void A_completed_classification_is_kept_and_a_foreign_signature_refused()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("2"), $"6: {SignedHistory.TextField("/V (x)")}");
        using var document = new PdfReader().Open(bytes);
        using var other = new PdfReader().Open(SignedHistory.Signed());
        var signature = document.GetSignatures(cancellationToken: Token).Single();

        var first = document.ClassifyChanges(signature, cancellationToken: Token);

        document.ClassifyChanges(signature, cancellationToken: Token).Should().BeSameAs(first);
        FluentActions.Invoking(() => document.ClassifyChanges(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => document.ClassifyChanges(other.GetSignatures().Single()))
            .Should().Throw<ArgumentException>().WithParameterName("signature");
        document.Dispose();
        FluentActions.Invoking(() => document.ClassifyChanges(signature)).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void Progress_is_reported_under_comparing_and_a_canceled_classification_throws_at_each_check()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("2"), $"""
            6: {SignedHistory.TextField("/V (x) /AP << /N 24 0 R >>")}
            24: {SignedHistory.Stream("q Q", "/Type /XObject /Subtype /Form /BBox [0 0 1 1]")}
            40: (orphan)
            """);
        var reports = new List<PdfProgress>();

        using (var fresh = new PdfReader().Open(bytes))
        {
            var listed = fresh.GetSignatures(cancellationToken: Token).Single();
            reports.Clear();
            fresh.ClassifyChanges(listed, new SynchronousProgress(reports.Add), Token);
        }

        reports.Where(report => report.Stage == PdfProgressStage.Comparing).Should().EndWith(new PdfProgress(PdfProgressStage.Comparing, 3, 3));

        var counting = default(OperationMonitor);
        using var probe = new PdfReader().Open(bytes);
        var probed = probe.GetSignatures(cancellationToken: Token).Single();
        probe.ClassifyChangesUnder(probed, ref counting);
        var checks = counting.Checks;
        checks.Should().BeGreaterThan(3);

        for (var cancelAt = 1L; cancelAt <= checks; cancelAt++)
        {
            using var canceled = new PdfReader().Open(bytes);
            var listed = canceled.GetSignatures(cancellationToken: Token).Single();
            _ = canceled.GetRevisions(cancellationToken: Token);
            var monitor = new OperationMonitor(null, default, cancelAt);
            FluentActions.Invoking(() => canceled.ClassifyChangesUnder(listed, ref monitor))
                .Should().Throw<OperationCanceledException>($"the classification was canceled at its check {cancelAt}");
            canceled.ClassifyChanges(listed, cancellationToken: Token).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, "a canceled call keeps nothing");
        }

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var late = new PdfReader().Open(bytes);
        var lateSignature = late.GetSignatures(cancellationToken: Token).Single();
        FluentActions.Invoking(() => late.ClassifyChanges(lateSignature, cancellationToken: cancellation.Token)).Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void A_catalog_moved_to_a_new_number_is_compared_with_the_signed_one()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("1"), $"""
            80: {SignedHistory.Catalog(entries: "/Perms << /DocMDP 5 0 R >> /DSS << /Certs [] >>")}
            """, root: "80 0 R");

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 80).Should().Be(PdfChangeClass.SecurityStore);
    }

    [Fact]
    public void A_form_its_fields_and_perms_written_apart_by_an_update_are_compared_with_the_signed_ones()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("2"), $"""
            1: << /Type /Catalog /Pages 2 0 R /AcroForm 81 0 R /Perms 83 0 R >>
            81: << /Fields 82 0 R /SigFlags 3 >>
            82: [4 0 R 6 0 R 25 0 R]
            83: << /DocMDP 5 0 R /UR3 63 0 R >>
            25: << /FT /Sig /T (Contreseing) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 26 0 R >>
            26: << /Type /Sig /ByteRange [0 1 2 3] /Contents <00> >>
            63: << /Type /Sig /ByteRange [0 1 2 3] /Contents <00> >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        ClassOf(changes, 81).Should().Be(PdfChangeClass.NewSignature);
        ClassOf(changes, 82).Should().Be(PdfChangeClass.NewSignature);
        ClassOf(changes, 83).Should().Be(PdfChangeClass.NewSignature);
    }

    [Fact]
    public void Perms_and_fields_written_apart_and_redefined_are_compared_key_by_key_and_item_by_item()
    {
        var catalog = "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields 82 0 R /SigFlags 3 >> /Perms 83 0 R >>";
        var signed = SignedHistory.Signed("1", extraObjects: $"1: {catalog}\n82: [4 0 R 6 0 R]\n83: << /DocMDP 5 0 R >>");
        var bytes = SignedHistory.Update(signed, """
            82: [4 0 R 6 0 R 22 0 R]
            83: << /DocMDP 5 0 R /UR3 63 0 R >>
            22: << /FT /Sig /T (Horodatage) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 23 0 R >>
            23: << /Type /DocTimeStamp /SubFilter /ETSI.RFC3161 /Contents <00> >>
            63: << /Type /Sig /ByteRange [0 1 2 3] /Contents <00> >>
            """);

        var changes = Classify(bytes);

        ClassOf(changes, 82).Should().Be(PdfChangeClass.DocumentTimestamp);
        ClassOf(changes, 83).Should().Be(PdfChangeClass.NewSignature);
        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, "usage rights are a signature, which DocMDP 1 forbids");
    }

    [Fact]
    public void A_widget_added_to_a_field_of_the_signed_revision_is_another_change()
    {
        var signed = SignedHistory.Signed("2", extraObjects: "6: << /FT /Tx /T (Name) /Kids [60 0 R] >>\n60: << /Parent 6 0 R /Type /Annot /Subtype /Widget /Rect [10 10 200 30] >>");
        var bytes = SignedHistory.Update(signed, """
            6: << /FT /Tx /T (Name) /Kids 84 0 R >>
            84: [60 0 R 61 0 R]
            61: << /Parent 6 0 R /Type /Annot /Subtype /Widget /Rect [10 40 200 60] >>
            """);

        var changes = Classify(bytes);

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, Describe(changes));
        ClassOf(changes, 6).Should().Be(PdfChangeClass.Other);
        ClassOf(changes, 84).Should().Be(PdfChangeClass.Other);
    }

    [Fact]
    public void A_certificate_the_store_drops_is_a_store_update()
    {
        var signed = SignedHistory.Signed("1", catalogEntries: "/DSS 20 0 R", extraObjects: $"20: << /Type /DSS /Certs [21 0 R] >>\n21: {SignedHistory.Stream("certificate")}");

        var changes = Classify(SignedHistory.Update(signed, "20: << /Type /DSS /Certs [] >>", freed: [21]));

        changes.Verdict.Should().Be(PdfChangeVerdict.AllowedChanges, Describe(changes));
        changes.Changes.Single(change => change.Id.Number == 21).Should().BeEquivalentTo(new { Kind = PdfObjectChangeKind.Freed, Class = PdfChangeClass.SecurityStore });
    }

    public static TheoryData<string, string, PdfChangeClass> MalformedUpdates => new()
    {
        { "form no dictionary", "1: << /Type /Catalog /Pages 2 0 R /AcroForm 85 0 R /Perms << /DocMDP 5 0 R >> >>\n85: 5", PdfChangeClass.Other },
        { "perms no dictionary", $"1: {SignedHistory.Catalog(entries: "/Perms 7")}", PdfChangeClass.Other },
        { "page no dictionary", "3: [1 2 3]", PdfChangeClass.Other },
        { "page tree kid no dictionary", "2: << /Type /Pages /Kids [3 0 R 86 0 R] /Count 2 >>\n86: 12", PdfChangeClass.Other },
        { "field no dictionary", $"1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 86 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}\n86: (field)", PdfChangeClass.Other },
        { "signature value no dictionary", $"1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 86 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}\n86: << /FT /Sig /T (Odd) /V 87 0 R >>\n87: 1", PdfChangeClass.NewSignature },
        { "page listed as a field", $"1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 3 0 R]", entries: "/Perms << /DocMDP 5 0 R >> ")}", PdfChangeClass.Other },
        { "page tree listed as an annotation", $"3: {SignedHistory.Page("[4 0 R 6 0 R 2 0 R]")}", PdfChangeClass.Other },
        { "annotations no array", $"3: {SignedHistory.Page("5")}", PdfChangeClass.Other },
    };

    [Theory]
    [MemberData(nameof(MalformedUpdates))]
    public void An_update_that_writes_a_structure_out_of_shape_is_classed_and_forbidden(string shape, string update, PdfChangeClass changeClass)
    {
        var changes = Classify(SignedHistory.Update(SignedHistory.Signed("1"), update));

        changes.Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, $"{shape}: {Describe(changes)}");
        changes.Changes.Should().Contain(change => change.Class == changeClass, shape);
    }

    [Fact]
    public void Annotations_written_direct_in_the_page_are_compared_by_value()
    {
        var page = SignedHistory.Page("[4 0 R 6 0 R << /Type /Annot /Subtype /Text /Rect [0 0 1 1] /Contents (a) >>]");
        var signed = SignedHistory.Signed("3", extraObjects: $"3: {page}");

        var changed = Classify(SignedHistory.Update(signed, $"3: {page.Replace("(a)", "(b)", StringComparison.Ordinal)}"));
        var added = Classify(SignedHistory.Update(signed, $"3: {page.Replace("]", " << /Type /Annot /Subtype /Text /Rect [2 2 3 3] >>]", StringComparison.Ordinal).Replace("[0 0 1 1 << /Type /Annot /Subtype /Text /Rect [2 2 3 3] >>]", "[0 0 1 1]", StringComparison.Ordinal)}"));

        ClassOf(changed, 3).Should().Be(PdfChangeClass.Other);
        added.Changes.Should().ContainSingle().Which.Class.Should().Be(PdfChangeClass.Other);
    }

    [Fact]
    public void A_classification_during_which_a_guard_cut_a_read_is_not_kept()
    {
        // The update redefines the page into an object longer than one may be: the views read it, cut.
        var bytes = SignedHistory.Update(SignedHistory.Signed(), $"3: {SignedHistory.Page().Replace(">>", "/Pad (" + new string('x', 4000) + ") >>", StringComparison.Ordinal)}");
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 2048 } }).Open(bytes);
        var signature = document.GetSignatures(cancellationToken: Token).Single();

        var first = document.ClassifyChanges(signature, cancellationToken: Token);

        document.ClassifyChanges(signature, cancellationToken: Token).Should().NotBeSameAs(first);
    }

    private static PdfSignatureChanges Classify(byte[] bytes, string? field = null)
    {
        using var document = new PdfReader().Open(bytes);
        var signatures = document.GetSignatures(cancellationToken: Token);
        var signature = field is null ? signatures[0] : signatures.Single(candidate => candidate.FieldName == field);
        return document.ClassifyChanges(signature, cancellationToken: Token);
    }

    private static PdfChangeClass ClassOf(PdfSignatureChanges changes, int number) => changes.Changes.Single(change => change.Id.Number == number).Class;

    private static string Describe(PdfSignatureChanges changes) => CorpusSignatureTests.Describe(changes);

    private static byte[] Rebuilt(string text) => Encoding.Latin1.GetBytes(text);

    /// <summary>Marks object <paramref name="number"/> free in the first table of <paramref name="bytes"/>, its offset kept as zero.</summary>
    private static byte[] FreeInFirstTable(byte[] bytes, int number)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var table = text.IndexOf("xref\n", StringComparison.Ordinal);
        var lines = text[table..].Split('\n');
        var start = int.Parse(lines[1].Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture);
        var row = table + "xref\n".Length + lines[1].Length + 1 + ((number - start) * 20);
        return Encoding.Latin1.GetBytes(text[..row] + "0000000000 00001 f \n" + text[(row + 20)..]);
    }

    /// <summary>Points the newest table's row for <paramref name="number"/> at <paramref name="offset"/>, adding it.</summary>
    private static byte[] PointAt(byte[] bytes, int number, long offset)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var table = text.LastIndexOf("\nxref\n", StringComparison.Ordinal) + "\nxref\n".Length;
        return Encoding.Latin1.GetBytes(text[..table] + $"{number} 1\n{offset:D10} 00000 n \n" + text[table..]);
    }

    private sealed class SynchronousProgress(Action<PdfProgress> report) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => report(value);
    }
}
