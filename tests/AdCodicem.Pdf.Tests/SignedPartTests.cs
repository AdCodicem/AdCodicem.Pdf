using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's tenth slice: no signature survives into a document made of copied pages — each value left out and reported —, a
/// certified part is refused unless the caller insists, a signed part refused or attached as its original as the caller
/// asks, signature material and a portfolio's members reported, and the version raised across parts.
/// </summary>
public partial class SignedPartTests
{
    private const string Pages = "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>";
    private const string Page = "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>";
    private const string Widget = "<< /Type /Annot /Subtype /Widget /FT /Sig /T (Signature1) /V 5 0 R /P 3 0 R /Rect [0 0 1 1] /AP << /N 6 0 R >> >>";
    private const string Signature = "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 10 20 30] /Contents <00> >>";
    private const string Certification =
        "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 10 20 30] /Contents <00> /Reference [<< /TransformMethod /DocMDP /TransformParams << /P 1 >> >>] >>";

    private static readonly PdfName V = PdfName.Get("V");
    private static readonly PdfName AF = PdfName.Get("AF");
    private static readonly PdfName EF = PdfName.Get("EF");

    [Fact]
    public void A_signature_field_is_copied_without_its_value_and_reported_by_its_name()
    {
        using var document = Signed();

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var widget = Annotation(extracted, 0, 0);
        widget.ContainsKey(V).Should().BeFalse("the value covered the bytes of another file");
        widget.GetName(PdfName.Get("FT")).Should().Be(PdfName.Get("Sig"));
        widget.GetDictionary(PdfName.Get("AP")).Should().NotBeNull("the appearance is kept");
        SignatureDictionaries(extracted).Should().Be(0);
        var entry = result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried);
        entry.Message.Should().Be("The signature field 4 0 R (Signature1) held an approval signature, which the copy leaves out.");
        entry.ObjectId.Should().Be(new PdfObjectId(4));
        entry.Part.Should().BeNull();
    }

    [Fact]
    public void A_signature_value_another_field_names_too_is_left_out_there_as_well()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 7 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R 7 0 R] /Extra [5 0 R] >>",
            Widget,
            Signature,
            "<< /Length 0 >>\nstream\n\nendstream",
            "<< /Type /Annot /Subtype /Widget /FT /Sig /T (Signature2) /V 5 0 R /P 3 0 R /Rect [0 0 1 1] >>");

        using var extracted = Extract(document);

        Annotation(extracted, 0, 0).ContainsKey(V).Should().BeFalse();
        Annotation(extracted, 0, 1).ContainsKey(V).Should().BeFalse("every reference to the value is left out, not only its field's");
        SignatureDictionaries(extracted).Should().Be(0);
        ((PdfArray)extracted.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Get("Extra"))!).Resolved(0).Should().Be(PdfNull.Instance, "an array keeps its place, as null");
    }

    [Fact]
    public void A_signature_value_written_direct_in_its_field_is_left_out()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            Pages,
            Page,
            $"<< /Type /Annot /Subtype /Widget /FT /Sig /T (Direct) /V {Signature} /P 3 0 R /Rect [0 0 1 1] >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Annotation(extracted, 0, 0).ContainsKey(V).Should().BeFalse();
        Annotation(extracted, 0, 0).Get(PdfName.Get("T")).Should().BeOfType<PdfString>().Which.ToText().Should().Be("Direct");
        result.Report.Count(PdfOperationCode.SignatureNotCarried).Should().Be(1);
    }

    [Theory]
    [InlineData(
        "<< /FT /Sig /T (Loose) /V {0} >>",
        "A signature field written direct (Loose) held an approval signature, which the copy leaves out.")]
    [InlineData(
        "<< /FT /Sig /T (Loose) /Kids [<< /T (Kid) /V {0} >>] >>",
        "A signature field written direct (Loose.Kid) held an approval signature, written direct in a field itself written direct, which ISO 32000 forbids: the copy could not leave it out, and it covers none of the bytes written.")]
    public void A_signature_value_written_direct_in_a_field_written_direct_is_left_out_where_the_field_writes_its_type(string field, string message)
    {
        using var document = Open(
            $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [{string.Format(CultureInfo.InvariantCulture, field, Signature)}] >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R >>");

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Message.Should().Be(message);
    }

    [Fact]
    public void A_signature_value_written_direct_in_a_field_reached_through_a_reference_to_a_reference_is_left_out()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R] >>",
            "<< /FT /Sig /T (Parent) /Kids [5 0 R] >>",
            "6 0 R",
            $"<< /Type /Annot /Subtype /Widget /Parent 4 0 R /T (Kid) /V {Signature} /Rect [0 0 1 1] >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Annotation(extracted, 0, 0).ContainsKey(V).Should().BeFalse("the kid is the object the chain ends at, whatever number led to it");
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.SignatureNotCarried)
            .Which.Message.Should().Be("The signature field 5 0 R (Parent.Kid) held an approval signature, which the copy leaves out.");
    }

    [Fact]
    public void A_placeholder_is_left_out_without_making_its_part_signed()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            Pages,
            Page,
            Widget,
            "<< /Type /Sig /Filter /Adobe.PPKLite /Contents <00> >>");

        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write([new(document, [0])], output, null, default, Settings(PdfSignedPartPolicy.Refuse));
        using var written = new PdfReader().Open(output.ToArray());

        Annotation(written, 0, 0).ContainsKey(V).Should().BeFalse();
        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Message.Should().Be("The signature field 4 0 R (Signature1) held an approval signature not signed yet, which the copy leaves out.");
    }

    [Fact]
    public void A_certified_document_is_refused_before_a_byte_is_written()
    {
        using var document = Certified();
        var output = new MemoryStream();

        var refusal = FluentActions.Invoking(() => document.Pages.Extract(output, [(PdfPageIndex)0])).Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
        refusal.FieldName.Should().Be("Signature1");
        refusal.Message.Should().StartWith("The pages of the document are certified — the signature field 4 0 R is the signature its /Perms /DocMDP names —");
        output.Length.Should().Be(0);
        document.Reader.WalkDepth.Should().Be(0, "the refusal ends the walk and the operation");

        var merge = FluentActions.Invoking(() => PageAssemblyWriter.Write([new(Signed(), [0]), new(document, [0])], output, null, default))
            .Should().Throw<PdfSignatureInvalidationException>().Which;
        merge.Message.Should().StartWith("The pages of part 1 are certified");
        output.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(true, PdfSignaturePermissionKind.DocMdp)]
    [InlineData(false, null)]
    public void A_refused_signature_whose_field_has_no_name_is_refused_without_one(bool certified, PdfSignaturePermissionKind? permission)
    {
        using var document = Open(
            $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> {(certified ? "/Perms << /DocMDP 5 0 R >>" : string.Empty)} >>",
            Pages,
            Page,
            Widget.Replace("/T (Signature1)", string.Empty, StringComparison.Ordinal),
            Signature);

        var refusal = FluentActions.Invoking(() => PageAssemblyWriter.Write([new(document, [0])], new MemoryStream(), null, default, Settings(PdfSignedPartPolicy.Refuse)))
            .Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.FieldName.Should().BeNull();
        refusal.Permission.Should().Be(permission);
        refusal.Message.Should().StartWith($"The pages of the document are {(certified ? "certified" : "signed")} — the signature field 4 0 R");
    }

    [Fact]
    public void A_certified_document_insisted_on_is_copied_and_its_certification_reported_voided()
    {
        using var document = Certified();

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0], new PdfSaveOptions { AllowInvalidatingSignatures = true });
        using var extracted = new PdfReader().Open(output.ToArray());

        SignatureDictionaries(extracted).Should().Be(0);
        result.Report.Entries.Select(entry => (entry.Code, entry.Message)).Should().Equal(
            (PdfOperationCode.CertificationVoided, "The part was certified by the signature field 4 0 R: the certification does not survive the copy of its pages, as PdfCertifiedPartPolicy.Insist allowed."),
            (PdfOperationCode.SignatureNotCarried, "The signature field 4 0 R (Signature1) held the certification, which the copy leaves out."));
        result.Report.Entries[0].ObjectId.Should().Be(new PdfObjectId(4));
        var form = extracted.Catalog!.GetDictionary(PdfName.Get("AcroForm"))!;
        var field = (PdfDictionary)form.GetArray(PdfName.Get("Fields"))!.Resolved(0);
        field.GetText(PdfName.Get("T")).Should().Be("Signature1");
        field.ContainsKey(PdfName.Get("V")).Should().BeFalse("the form carries the field, its value left out");
        form.GetInteger(PdfName.Get("SigFlags")).Should().Be(1, "AppendOnly would ask a reader to keep a signature the copy no longer holds");
    }

    [Fact]
    public void A_signed_part_is_refused_under_the_refuse_policy_and_a_certified_one_insisted_on_too()
    {
        using var signed = Signed();
        using var certified = Certified();
        var output = new MemoryStream();

        var refusal = FluentActions.Invoking(() => PageAssemblyWriter.Write([new(signed, [0])], output, null, default, Settings(PdfSignedPartPolicy.Refuse)))
            .Should().Throw<PdfSignatureInvalidationException>().Which;
        var insisted = FluentActions.Invoking(() => PageAssemblyWriter.Write(
                [new(certified, [0])], output, null, default, Settings(PdfSignedPartPolicy.Refuse, PdfCertifiedPartPolicy.Insist)))
            .Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.Message.Should().Be("The pages of the document are signed — the signature field 4 0 R holds a signature —, and a copy of them carries no signature: the policy for signed parts, PdfSignedPartPolicy.Refuse, refuses it.");
        refusal.FieldName.Should().Be("Signature1");
        refusal.Permission.Should().BeNull();
        insisted.Permission.Should().BeNull("insisted on, a certification is a signature like another");
        output.Length.Should().Be(0);
    }

    [Fact]
    public void Under_attach_original_the_part_s_file_is_attached_to_its_first_page_and_named()
    {
        var file = SignedFile();
        using var unsigned = Open("<< /Type /Catalog /Pages 2 0 R >>", Pages, "<< /Type /Page /Parent 2 0 R >>");
        using var signed = new PdfReader().Open(file);

        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(
            [new(unsigned, [0]), new(signed, [0, 1])], output, null, default, Settings(PdfSignedPartPolicy.AttachOriginal));
        using var written = new PdfReader().Open(output.ToArray());

        written.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(AF).Should().BeFalse();
        written.Pages[(PdfPageIndex)2].Dictionary.ContainsKey(AF).Should().BeFalse("only the part's first page names it");
        var files = (PdfArray)written.Pages[(PdfPageIndex)1].Dictionary.Get(AF)!;
        files.Count.Should().Be(2, "the page's own associated file comes first");
        ((PdfDictionary)files.Resolved(0)).Get(PdfName.Get("UF")).Should().BeOfType<PdfString>().Which.ToText().Should().Be("own.xml");
        var specification = (PdfDictionary)files.Resolved(1);
        specification.GetName(PdfName.Get("AFRelationship")).Should().Be(PdfName.Get("Source"));
        specification.Get(PdfName.Get("UF")).Should().BeOfType<PdfString>().Which.ToText().Should().Be("part-1.pdf");
        specification.Get(PdfName.Get("F")).Should().BeOfType<PdfString>().Which.ToText().Should().Be("part-1.pdf");
        var original = (PdfStream)specification.GetDictionary(EF)!.Get(PdfName.Get("F"))!;
        original.GetRawBytes().ToArray().Should().Equal(file, "the original is the file, byte for byte");
        original.Dictionary.GetName(PdfName.Subtype).Should().Be(PdfName.Get("application/pdf"));
        original.Dictionary.GetDictionary(PdfName.Get("Params"))!.GetInteger(PdfName.Get("Size")).Should().Be(file.Length);
        original.Dictionary.ContainsKey(PdfName.Get("Filter")).Should().BeFalse("the evidence is the exact bytes");
        var tree = written.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Get("EmbeddedFiles"))!.GetArray(PdfName.Names)!;
        tree[0].Should().BeOfType<PdfString>().Which.ToText().Should().Be("part-1.pdf");
        ((PdfReference)tree[1]).Id.Should().Be(((PdfReference)files[1]).Id);
        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Message.Should().Be(
            "The signature field 4 0 R (Signature1) held an approval signature, which the copy leaves out; the part's original file, which the signature covers, is attached to page 1 as an associated file.");
        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Part.Should().Be(1);
    }

    [Fact]
    public void A_document_given_in_two_parts_has_its_original_written_once_and_unsigned_parts_none()
    {
        using var signed = new PdfReader().Open(SignedFile());
        using var unsigned = Open("<< /Type /Catalog /Pages 2 0 R >>", Pages, "<< /Type /Page /Parent 2 0 R >>");

        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(
            [new(signed, [1]), new(unsigned, [0]), new(signed, [0])], output, null, default, Settings(PdfSignedPartPolicy.AttachOriginal));
        using var written = new PdfReader().Open(output.ToArray());

        var first = (PdfArray)written.Pages[(PdfPageIndex)0].Dictionary.Get(AF)!;
        var third = (PdfArray)written.Pages[(PdfPageIndex)2].Dictionary.Get(AF)!;
        ((PdfReference)first[0]).Id.Should().Be(((PdfReference)third[1]).Id);
        written.Pages[(PdfPageIndex)1].Dictionary.ContainsKey(AF).Should().BeFalse();
        written.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Get("EmbeddedFiles"))!.GetArray(PdfName.Names)!.Count.Should().Be(2);
        result.Report.Count(PdfOperationCode.SignatureNotCarried).Should().Be(2, "each part of the signed document says so");
    }

    [Fact]
    public void The_original_of_a_document_read_from_a_file_is_named_after_it_and_a_blank_first_page_names_it_too()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var builder = new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>")
                .WithObject(2, "<< /Type /Pages /Kids [9 0 R 3 0 R] /Count 2 /MediaBox [0 0 10 10] >>")
                .WithObject(3, Page)
                .WithObject(4, Widget)
                .WithObject(5, Signature);
            var path = Path.Combine(directory.FullName, "contrat-signé.pdf");
            File.WriteAllBytes(path, builder.BuildClassic(rootNumber: 1));
            using var document = new PdfReader().Open(path);
            document.Pages[(PdfPageIndex)0].IsStandIn.Should().BeTrue();

            var output = new MemoryStream();
            _ = PageAssemblyWriter.Write([new(document, [0, 1]), new(document, [1])], output, null, default, Settings(PdfSignedPartPolicy.AttachOriginal));
            using var written = new PdfReader().Open(output.ToArray());

            var specification = (PdfDictionary)((PdfArray)written.Pages[(PdfPageIndex)0].Dictionary.Get(AF)!).Resolved(0);
            specification.Get(PdfName.Get("UF")).Should().BeOfType<PdfString>().Which.ToText().Should().Be("contrat-signé.pdf");
            specification.Get(PdfName.Get("F")).Should().BeOfType<PdfString>().Which.ToText().Should().Be("contrat-sign_.pdf");
            specification.Get(PdfName.Get("Desc")).Should().BeOfType<PdfString>().Which.ToText().Should().Be("The original file of part 0, whose signatures cover its bytes.");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void A_document_time_stamp_is_named_for_what_it_is()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            Pages,
            Page,
            Widget,
            "<< /Type /DocTimeStamp /SubFilter /ETSI.RFC3161 /ByteRange [0 10 20 30] /Contents <00> >>");

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Message.Should().Contain("held a document time stamp, which the copy leaves out");
    }

    [Fact]
    public void Signature_material_is_reported_as_such_and_not_as_an_unknown_key()
    {
        using var document = Open("<< /Type /Catalog /Pages 2 0 R /DSS << /Certs [] >> /Legal << >> >>", Pages, "<< /Type /Page /Parent 2 0 R >>");

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Select(entry => (entry.Code, entry.Message)).Should().Equal(
            (PdfOperationCode.SignatureMaterialDropped, "The catalog's /DSS belongs to signatures the document written does not carry: it was left out."),
            (PdfOperationCode.SignatureMaterialDropped, "The catalog's /Legal belongs to signatures the document written does not carry: it was left out."));
    }

    [Fact]
    public void A_portfolio_contributes_its_pages_and_counts_its_members_once_each()
    {
        // The tree's root has a direct kid and two indirect ones; 8 names the root again, and 7 twice: each node counts once.
        using var portfolio = Open(
            "<< /Type /Catalog /Pages 2 0 R /Collection << /View /D >> /Names << /EmbeddedFiles 6 0 R >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Filespec /F (a) >>",
            "<< /Type /Filespec /F (b) >>",
            "<< /Kids [<< /Names [(a) 4 0 R] >> 7 0 R 8 0 R 7 0 R] >>",
            "<< /Names [(b) 5 0 R (c) 5 0 R] >>",
            "<< /Kids [6 0 R 9 0 R] /Names [(d) 4 0 R (e)] >>",
            "(no node)");
        using var empty = Open("<< /Type /Catalog /Pages 2 0 R /Collection << >> >>", Pages, "<< /Type /Page /Parent 2 0 R >>");

        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write([new(portfolio, [0]), new(empty, [0])], output, null, default);
        using var written = new PdfReader().Open(output.ToArray());

        written.Pages.Count.Should().Be(2);
        written.Catalog!.ContainsKey(PdfName.Get("Collection")).Should().BeFalse();
        var entries = result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.PortfolioCoverOnly).ToList();
        entries.Select(entry => (entry.Message, entry.Part)).Should().Equal(
            ("The part is a portfolio: its pages, the cover a viewer shows in its place, are carried; its 4 members are not unpacked, and its /Collection was left out.", 0),
            ("The part is a portfolio: its pages, the cover a viewer shows in its place, are carried; its 0 members are not unpacked, and its /Collection was left out.", 1));
        written.Catalog.ContainsKey(PdfName.Names).Should().BeFalse("a portfolio's members are not unpacked");
        result.Report.Entries.Should().NotContain(
            entry => entry.Code == PdfOperationCode.CatalogEntryDropped, "the attachments' merge owns the tree, and leaves a portfolio's members to its report");
    }

    [Fact]
    public void A_portfolio_of_one_member_says_so()
    {
        using var portfolio = Open(
            "<< /Type /Catalog /Pages 2 0 R /Collection << >> /Names << /EmbeddedFiles << /Names [(a) 4 0 R] >> >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Filespec /F (a) >>");

        var result = portfolio.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.PortfolioCoverOnly && entry.Message.Contains("its 1 member is not unpacked", StringComparison.Ordinal));
    }

    [Fact]
    public void A_later_part_needing_a_later_version_raises_the_base_s_and_is_named()
    {
        using var older = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, Pages).WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1, version: "1.4"));
        using var newer = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, Pages).WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1, version: "2.0"));

        var raised = PageAssemblyWriter.Write([new(older, [0]), new(newer, [0])], new MemoryStream(), null, default);
        var kept = PageAssemblyWriter.Write([new(newer, [0]), new(older, [0])], new MemoryStream(), null, default);
        var alone = older.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        raised.Version.Should().Be(PdfVersion.Create("2.0"));
        raised.Diagnostics.Single(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteVersionRaised).Message.Should().Be(
            "The version written was raised from 1.4 to 2.0: in part 1, the version the document declares, 2.0, needs it.");
        kept.Version.Should().Be(PdfVersion.Create("2.0"));
        kept.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteVersionRaised, "the base needs it already");
        alone.Version.Should().Be(PdfVersion.Create("1.4"));
        alone.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteVersionRaised);
    }

    [Fact]
    public void A_canceled_assembly_of_signed_parts_ends_every_operation_at_each_of_its_checks()
    {
        using var signed = new PdfReader().Open(SignedFile());
        using var portfolio = Open(
            "<< /Type /Catalog /Pages 2 0 R /Collection << >> /Names << /EmbeddedFiles << /Names [(a) 4 0 R] >> >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Filespec /F (a) >>");
        var settings = Settings(PdfSignedPartPolicy.AttachOriginal);

        for (var cancelAt = 1L; ; cancelAt++)
        {
            try
            {
                _ = PageAssemblyWriter.Write([new(signed, [0]), new(portfolio, [0])], new MemoryStream(), null, new OperationMonitor(null, default, cancelAt), settings);
                cancelAt.Should().BeGreaterThan(5, "the walks, the copy and the original each check the token");
                break;
            }
            catch (OperationCanceledException)
            {
                signed.Reader.WalkDepth.Should().Be(0);
                portfolio.Reader.WalkDepth.Should().Be(0);
            }
        }

        PageAssemblyWriter.Write([new(signed, [0])], new MemoryStream(), null, default, settings).Report.IsEmpty.Should().BeFalse();
    }

    [Fact]
    public void A_signature_field_without_a_name_is_reported_by_its_object()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            Pages,
            Page,
            "<< /Type /Annot /Subtype /Widget /FT /Sig /V 5 0 R /P 3 0 R /Rect [0 0 1 1] >>",
            Signature);

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Message.Should().Be(
            "The signature field 4 0 R held an approval signature, which the copy leaves out.");
    }

    [Fact]
    public void A_usage_rights_signature_a_field_holds_is_named_for_what_it_is()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> /Perms << /UR3 5 0 R >> >>",
            Pages,
            Page,
            Widget,
            "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 10 20 30] /Contents <00> /Reference [<< /TransformMethod /UR3 >>] >>");

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Message.Should().Be(
            "The signature field 4 0 R (Signature1) held a usage-rights signature, which the copy leaves out.");
    }

    [Fact]
    public void An_original_named_as_a_key_of_a_part_s_tree_is_listed_under_a_key_of_its_own_and_reported()
    {
        using var named = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(part-1.pdf) 4 0 R] >> >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Filespec /F (part-1.pdf) /UF (part-1.pdf) >>");
        using var signed = new PdfReader().Open(SignedFile());

        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(
            [new(named, [0]), new(signed, [0])], output, null, default, Settings(PdfSignedPartPolicy.AttachOriginal));
        using var written = new PdfReader().Open(output.ToArray());

        var tree = written.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Get("EmbeddedFiles"))!.GetArray(PdfName.Names)!;
        tree.Where(item => item is PdfString).Select(item => ((PdfString)item).ToText()).Should().Equal("part-1.pdf", "part-1.pdf~2");
        ((PdfDictionary)tree.Resolved(1)).ContainsKey(PdfName.Get("AFRelationship")).Should().BeFalse("the base keeps its key");
        var files = (PdfArray)written.Pages[(PdfPageIndex)1].Dictionary.Get(AF)!;
        ((PdfReference)tree[3]).Id.Should().Be(((PdfReference)files[1]).Id, "the key renamed lists the original");
        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.AttachmentKeyRenamed).Part.Should().Be(1);
    }

    [Fact]
    public void Originals_of_two_files_of_one_name_are_listed_under_two_names()
    {
        var first = Directory.CreateTempSubdirectory();
        var second = Directory.CreateTempSubdirectory();

        try
        {
            File.WriteAllBytes(Path.Combine(first.FullName, "contract.pdf"), SignedFile());
            File.WriteAllBytes(Path.Combine(second.FullName, "contract.pdf"), SignedFile());
            using var one = new PdfReader().Open(Path.Combine(first.FullName, "contract.pdf"));
            using var other = new PdfReader().Open(Path.Combine(second.FullName, "contract.pdf"));

            var output = new MemoryStream();
            _ = PageAssemblyWriter.Write([new(one, [0]), new(other, [0])], output, null, default, Settings(PdfSignedPartPolicy.AttachOriginal));
            using var written = new PdfReader().Open(output.ToArray());

            var tree = written.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Get("EmbeddedFiles"))!.GetArray(PdfName.Names)!;
            tree.Where(item => item is PdfString).Select(item => ((PdfString)item).ToText()).Should().Equal("contract.pdf", "contract.pdf (2)");
        }
        finally
        {
            first.Delete(recursive: true);
            second.Delete(recursive: true);
        }
    }

    [Fact]
    public void An_original_follows_associated_files_the_page_writes_direct()
    {
        using var signed = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>")
            .WithObject(2, Pages)
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] /AF [<< /Type /Filespec /UF (own.xml) >>] >>")
            .WithObject(4, Widget)
            .WithObject(5, Signature)
            .BuildClassic(rootNumber: 1));

        var output = new MemoryStream();
        _ = PageAssemblyWriter.Write([new(signed, [0])], output, null, default, Settings(PdfSignedPartPolicy.AttachOriginal));
        using var written = new PdfReader().Open(output.ToArray());

        var files = (PdfArray)written.Pages[(PdfPageIndex)0].Dictionary.Get(AF)!;
        files.Count.Should().Be(2);
        ((PdfDictionary)files.Resolved(0)).Get(PdfName.Get("UF")).Should().BeOfType<PdfString>().Which.ToText().Should().Be("own.xml");
        ((PdfDictionary)files.Resolved(1)).GetName(PdfName.Get("AFRelationship")).Should().Be(PdfName.Get("Source"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    public void A_source_that_shrank_since_it_was_read_fails_the_copy_of_its_original(int cut)
    {
        var file = SignedFile();
        using var source = new ShrinkingSource(file, cut);
        using var signed = new PdfReader().Open(source, ownsSource: false);
        source.Shrunk = true;

        var copy = FluentActions.Invoking(() => PageAssemblyWriter.Write([new(signed, [0])], new MemoryStream(), null, default, Settings(PdfSignedPartPolicy.AttachOriginal)));

        copy.Should().Throw<IOException>().WithMessage(
            $"The source ended at byte {file.Length - cut}, {cut} bytes short of the {file.Length} it held when the document was read: the file changed since.");
    }

    [Fact]
    public void An_original_is_copied_a_buffer_at_a_time_each_checking_the_token()
    {
        const int Padding = (2 * DocumentRewriter.CopyBufferLength) + 1000;
        var large = Padded(Padding);
        using var small = new PdfReader().Open(Padded(0));
        using var signed = new PdfReader().Open(large);
        var buffers = (large.Length + DocumentRewriter.CopyBufferLength - 1) / DocumentRewriter.CopyBufferLength;

        var copied = ChecksOf(signed, Settings(PdfSignedPartPolicy.AttachOriginal));
        var one = ChecksOf(small, Settings(PdfSignedPartPolicy.AttachOriginal));

        (copied - one).Should().BeGreaterThanOrEqualTo(buffers - 1, "a cancel stops the copy of a large original before its next buffer");

        // A signed file whose original is as long as an unused stream of `padding` bytes makes it.
        static byte[] Padded(int padding) => new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>")
            .WithObject(2, Pages)
            .WithObject(3, Page)
            .WithObject(4, Widget)
            .WithObject(5, Signature)
            .WithObject(6, "<< /Length 0 >>\nstream\n\nendstream")
            .WithObject(7, $"<< /Length {padding} >>\nstream\n{new string('x', padding)}\nendstream")
            .BuildClassic(rootNumber: 1);
    }

    [Fact]
    public void A_portfolio_s_members_are_counted_a_node_at_a_time_each_checking_the_token()
    {
        const int Kids = 20;
        var kids = new StringBuilder();

        for (var kid = 0; kid < Kids; kid++)
        {
            kids.Append(CultureInfo.InvariantCulture, $"<< /Names [({kid}) 4 0 R] >> ");
        }

        using var tree = Open(
            $"<< /Type /Catalog /Pages 2 0 R /Collection << >> /Names << /EmbeddedFiles << /Kids [{kids}] >> >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Filespec /F (a) >>");
        using var leaf = Open(
            "<< /Type /Catalog /Pages 2 0 R /Collection << >> /Names << /EmbeddedFiles << /Names [(a) 4 0 R] >> >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Filespec /F (a) >>");

        var walked = ChecksOf(tree, Settings(PdfSignedPartPolicy.CarryUnsigned));
        var single = ChecksOf(leaf, Settings(PdfSignedPartPolicy.CarryUnsigned));

        (walked - single).Should().BeGreaterThanOrEqualTo(Kids, "a cancel stops the walk of a large tree of members before its next node");
    }

    [Theory]
    [InlineData("0 10 20 30", true)]
    [InlineData("0 10 20 30 40 50", true)]
    [InlineData("0 10", false)]
    [InlineData("0 10 20", false)]
    [InlineData("0 10 20 30 40", false)]
    public void A_byte_range_signs_when_it_holds_two_pairs_or_more(string range, bool signs)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            Pages,
            Page,
            Widget,
            $"<< /Type /Sig /ByteRange [{range}] /Contents <00> >>",
            "<< /Length 0 >>\nstream\n\nendstream");

        var copy = FluentActions.Invoking(() => PageAssemblyWriter.Write([new(document, [0])], new MemoryStream(), null, default, Settings(PdfSignedPartPolicy.Refuse)));

        if (signs)
        {
            copy.Should().Throw<PdfSignatureInvalidationException>();
        }
        else
        {
            copy.Should().NotThrow("a range of fewer than two pairs, or an odd count, is a placeholder: nothing signed");
        }
    }

    [Theory]
    [InlineData("10", true)]
    [InlineData("(10)", false)]
    public void A_byte_range_written_by_reference_signs_when_its_items_are_integers(string item, bool signs)
    {
        // Two signatures share the range, which names one item twice: each object is judged once.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 9 0 R] >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R 9 0 R] >>",
            Widget,
            "<< /Type /Sig /ByteRange 7 0 R /Contents <00> >>",
            "<< /Length 0 >>\nstream\n\nendstream",
            "[0 8 0 R 8 0 R 30]",
            item,
            "<< /Type /Annot /Subtype /Widget /FT /Sig /T (Signature2) /V 10 0 R /P 3 0 R /Rect [0 0 1 1] >>",
            "<< /Type /Sig /ByteRange 7 0 R /Contents <00> >>");

        var copy = FluentActions.Invoking(() => PageAssemblyWriter.Write([new(document, [0])], new MemoryStream(), null, default, Settings(PdfSignedPartPolicy.Refuse)));

        if (signs)
        {
            copy.Should().Throw<PdfSignatureInvalidationException>();
        }
        else
        {
            copy.Should().NotThrow("a range that is no pairs of integers signs nothing: the values are placeholders");
        }
    }

    [Fact]
    public void A_field_tree_a_guard_cut_while_it_was_read_refuses_the_copy()
    {
        // Six fields lie in turn in two object streams of 17 MB each, which the reader cannot keep together: the walk decodes
        // each stream again for every other field, past a guard of one pass, which reads the last fields as null. A field read
        // as null could have held a signature the copy would then carry.
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [11 0 R 12 0 R 13 0 R 14 0 R 15 0 R 16 0 R] >> >>");
        var tree = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        var page = file.Object(3, "<< /Type /Page /Parent 2 0 R >>");
        var odd = file.PaddedObjectStream(21, [(11, "<< /FT /Sig /T (a) >>"), (13, "<< /FT /Sig /T (c) >>"), (15, "<< /FT /Sig /T (e) >>")], 17 * 1024 * 1024);
        var even = file.PaddedObjectStream(22, [(12, "<< /FT /Sig /T (b) >>"), (14, "<< /FT /Sig /T (d) >>"), (16, "<< /FT /Sig /T (f) >>")], 17 * 1024 * 1024);
        file.CompressedCrossReferenceStream(
            23,
            24,
            number => number switch
            {
                1 => (1, catalog, 0),
                2 => (1, tree, 0),
                3 => (1, page, 0),
                21 => (1, odd, 0),
                22 => (1, even, 0),
                11 or 13 or 15 => (2, 21, (number - 11) / 2),
                12 or 14 or 16 => (2, 22, (number - 12) / 2),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 0, Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } })
            .Open(file.Bytes);
        var output = new MemoryStream();

        FluentActions.Invoking(() => document.Pages.Extract(output, [(PdfPageIndex)0])).Should().Throw<PdfLimitExceededException>();
        output.Length.Should().Be(0);
    }

    private static AssemblySettings Settings(PdfSignedPartPolicy signed, PdfCertifiedPartPolicy certified = PdfCertifiedPartPolicy.Refuse) =>
        AssemblySettings.Default with { SignedParts = signed, CertifiedParts = certified };

    /// <summary>A document of one page signed by an approval signature in a widget that is its field.</summary>
    private static PdfDocument Signed() => Open(
        "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] /SigFlags 3 >> >>",
        Pages,
        Page,
        Widget,
        Signature,
        "<< /Length 0 >>\nstream\n\nendstream");

    /// <summary>A document of one page certified by the signature its widget's field holds.</summary>
    private static PdfDocument Certified() => Open(
        "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] /SigFlags 3 >> /Perms << /DocMDP 5 0 R >> >>",
        Pages,
        Page,
        Widget,
        Certification,
        "<< /Length 0 >>\nstream\n\nendstream");

    /// <summary>A file of two pages, signed on the first, which has an associated file of its own.</summary>
    private static byte[] SignedFile() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R 7 0 R] /Count 2 /MediaBox [0 0 10 10] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] /AF 8 0 R >>")
        .WithObject(4, Widget)
        .WithObject(5, Signature)
        .WithObject(7, "<< /Type /Page /Parent 2 0 R >>")
        .WithObject(8, "[<< /Type /Filespec /UF (own.xml) /AFRelationship /Data >>]")
        .BuildClassic(rootNumber: 1);

    private static PdfDictionary Annotation(PdfDocument document, int page, int index) =>
        (PdfDictionary)((PdfArray)document.Pages[(PdfPageIndex)page].Dictionary.Get(PdfName.Get("Annots"))!).Resolved(index);

    /// <summary>Counts the objects of <paramref name="document"/> that are signature dictionaries: what signed bytes.</summary>
    private static int SignatureDictionaries(PdfDocument document)
    {
        var count = 0;

        for (var number = 1; number <= document.ObjectCount; number++)
        {
            if (document.GetObject(new PdfObjectId(number)) is PdfDictionary dictionary && dictionary.ContainsKey(PdfName.Get("ByteRange")))
            {
                count++;
            }
        }

        return count;
    }

    private static PdfDocument Extract(PdfDocument document)
    {
        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        return new PdfReader().Open(output.ToArray());
    }

    private static PdfDocument Open(params string[] bodies)
    {
        var builder = new TestPdfBuilder();

        for (var index = 0; index < bodies.Length; index++)
        {
            builder.WithObject(index + 1, bodies[index]);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    /// <summary>The checks of the token an assembly of <paramref name="document"/>'s first page makes in its reader.</summary>
    private static long ChecksOf(PdfDocument document, AssemblySettings settings)
    {
        _ = PageAssemblyWriter.Write([new(document, [0])], new MemoryStream(), null, default, settings);
        return document.Reader.LastOperationChecks;
    }

    /// <summary>A source in memory whose last <paramref name="cut"/> bytes go once <see cref="Shrunk"/> is set, as a file cut while it is read.</summary>
    private sealed class ShrinkingSource(byte[] data, int cut) : PdfFileSource
    {
        public bool Shrunk { get; set; }

        public override long Length => data.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            var end = Shrunk ? data.Length - cut : data.Length;

            if (offset >= end)
            {
                return 0;
            }

            var count = (int)Math.Min(buffer.Length, end - offset);
            data.AsSpan((int)offset, count).CopyTo(buffer);
            return count;
        }
    }
}
