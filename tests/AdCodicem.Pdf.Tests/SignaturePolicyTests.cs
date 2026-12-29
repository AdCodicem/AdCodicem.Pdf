using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>What a save does with a signed document, one that grants usage rights and a dynamic XFA form, whatever changed (M09 slice 4).</summary>
public sealed class SignaturePolicyTests
{
    private static readonly PdfSaveOptions Update = new() { Mode = PdfSaveMode.Incremental };
    private static readonly PdfSaveOptions Insisting = Update with { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures };
    private static readonly PdfSaveOptions Refusing = Update with { Signatures = PdfSignaturePolicy.RefuseSignedDocuments };

    private static readonly Dictionary<string, (Action<PdfDocument> Change, string Said)> Changes = new(StringComparer.Ordinal)
    {
        ["marks"] = (Mark, "The document changed (marks on its pages) "),
        ["an image"] = (
            document => new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().Image(PdfImageSource.FromStream(static () => new MemoryStream(ImageFiles.Jpeg(10, 10, 1)))).Build()),
            "The document changed (marks on its pages) "),
        ["a drawing"] = (
            document => new PdfStamper().Draw(document, (PdfPageIndex)0, static canvas => canvas.Content.Rectangle(0, 0, 1, 1).Fill()),
            "The document changed (marks on its pages) "),
        ["geometry"] = (document => document.Pages.Crop(PdfCropArea.Margins(10)), "The document changed (the geometry of its pages) "),
        ["turned"] = (document => document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90), "The document changed (its pages moved, turned, added or removed) "),
        ["information"] = (document => document.SetInfo(new PdfDictionary()), "The document changed "),
        ["marks and turned"] = (
            document =>
            {
                document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);
                Mark(document);
            },
            "The document changed (marks on its pages; its pages moved, turned, added or removed) "),
    };

    public static TheoryData<string> Kinds => [.. Changes.Keys];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_change_an_approval_signature_allows_is_written_after_it_and_reported(string kind)
    {
        var file = SignedHistory.Signed();
        using var document = new PdfReader().Open(file);
        Changes[kind].Change(document);

        var (result, bytes) = Save(document, Update);

        bytes.AsSpan(0, file.Length).SequenceEqual(file).Should().BeTrue();
        var entry = result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ChangedAfterSignature).Which;
        entry.Message.Should().Be(Changes[kind].Said + "after it was signed (the signature field 4 0 R): each signature still covers the bytes it signed, and none covers the change, which a validator shows.");
        entry.PageIndex.Should().BeNull();
        result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.UsageRightsBroken || entry.Code == PdfOperationCode.XfaPlaceholderChanged);
        result.Diagnostics.Contains(PdfDiagnosticCode.WriteSignatureInvalidated).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Any_change_of_a_signed_document_is_refused_when_asked_and_nothing_written(string kind)
    {
        using var document = new PdfReader().Open(SignedHistory.Signed());
        Changes[kind].Change(document);
        using var output = new MemoryStream();

        foreach (var options in (PdfSaveOptions[])[Refusing, Refusing with { Mode = PdfSaveMode.FullRewrite }])
        {
            FluentActions.Invoking(() => document.Save(output, options)).Should().Throw<PdfSignatureInvalidationException>()
                .WithMessage("The document is signed (the signature field 4 0 R), and PdfSignaturePolicy.RefuseSignedDocuments refuses to change it: *");
        }

        output.Length.Should().Be(0);
    }

    [Fact]
    public async Task An_asynchronous_save_refuses_a_signed_document_in_its_task()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed());
        Mark(document);
        using var output = new MemoryStream();

        await FluentActions.Awaiting(() => document.SaveAsync(output, Refusing, cancellationToken: TestContext.Current.CancellationToken).AsTask())
            .Should().ThrowAsync<PdfSignatureInvalidationException>();

        output.Length.Should().Be(0);
    }

    [Fact]
    public void An_update_that_changes_nothing_of_a_signed_document_writes_it_as_it_is_under_every_policy()
    {
        var file = SignedHistory.Signed();

        foreach (var options in (PdfSaveOptions[])[Update, Insisting, Refusing, Refusing with { Version = PdfOutputVersion.Pdf17 }])
        {
            using var document = new PdfReader().Open(file);
            var (result, bytes) = Save(document, options);

            bytes.Should().Equal(file);
            result.Report.Entries.Should().BeEmpty();
        }
    }

    [Fact]
    public void A_page_turned_by_nothing_is_no_change()
    {
        var file = SignedHistory.Signed();
        using var document = new PdfReader().Open(file);
        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.None);

        Save(document, Refusing).Bytes.Should().Equal(file);
    }

    [Fact]
    public void A_version_raised_is_a_change_of_a_signed_document()
    {
        var file = SignedHistory.Signed();
        using var document = new PdfReader().Open(file);

        FluentActions.Invoking(() => Save(document, Refusing with { Version = PdfOutputVersion.Pdf20 })).Should().Throw<PdfSignatureInvalidationException>();
        Save(document, Update with { Version = PdfOutputVersion.Pdf20 }).Result.Report.Entries.Should().ContainSingle()
            .Which.Message.Should().StartWith("The document changed after it was signed");
    }

    [Fact]
    public void A_full_rewrite_of_a_signed_document_that_changes_nothing_is_refused_as_what_breaks_its_signatures()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed());

        FluentActions.Invoking(() => Save(document, new PdfSaveOptions { Signatures = PdfSignaturePolicy.RefuseSignedDocuments }))
            .Should().Throw<PdfSignatureInvalidationException>().WithMessage("The document holds a signature, the signature field 4 0 R, which a full rewrite invalidates*");
    }

    [Theory]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("3")]
    public void A_certification_that_forbids_marks_refuses_them_and_insisted_is_not_said_to_be_kept(string permission)
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: permission));
        Mark(document);

        FluentActions.Invoking(() => Save(document, Update)).Should().Throw<PdfSignatureInvalidationException>()
            .Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
        FluentActions.Invoking(() => Save(document, Refusing)).Should().Throw<PdfSignatureInvalidationException>()
            .Which.Permission.Should().BeNull("the policy refuses the document, whatever its certification allows");
        var (result, _) = Save(document, Insisting);

        result.Diagnostics.Should().ContainSingle(report => report.Code == PdfDiagnosticCode.WriteSignatureInvalidated);
        result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.ChangedAfterSignature);
    }

    [Fact]
    public void A_field_lock_the_change_leaves_alone_keeps_its_signature_named()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(fieldLock: "/Action /All"));
        Mark(document);

        var (result, _) = Save(document, Update);

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ChangedAfterSignature);
    }

    [Fact]
    public void A_signature_taken_out_by_the_edit_is_still_one_of_the_file()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed());
        var catalog = document.Catalog!.Clone();
        catalog.Remove(PdfName.Get("AcroForm"));
        document.SetObject(new PdfObjectId(1), catalog);

        FluentActions.Invoking(() => Save(document, Refusing)).Should().Throw<PdfSignatureInvalidationException>();
    }

    [Fact]
    public void The_room_reserved_for_a_signature_is_none()
    {
        // /ByteRange [0 /********** ...]: the values a signing tool writes before it signs.
        var file = SignedFiles.Builder().WithObject(5, "<< /Type /Sig /ByteRange [0 /A /B /C] /Contents <0000> >>").BuildClassic(1);
        using var document = new PdfReader().Open(file);
        Mark(document);

        Save(document, Refusing).Result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.ChangedAfterSignature);
        Save(document, new PdfSaveOptions { Signatures = PdfSignaturePolicy.RefuseSignedDocuments }).Result.Report.Entries
            .Should().NotContain(entry => entry.Code == PdfOperationCode.ChangedAfterSignature);
    }

    [Theory]
    [InlineData(8, "")]
    [InlineData(9, " and 1 more")]
    [InlineData(10, " and 2 more")]
    public void Past_eight_signatures_the_others_are_counted(int count, string others)
    {
        var fields = string.Join(' ', Enumerable.Repeat("<< /FT /Sig /V << /ByteRange [0 1 2 3] >> >>", count));
        using var document = new PdfReader().Open(SignedFiles.Builder($"/AcroForm << /Fields [{fields}] >>").BuildClassic(1));
        Mark(document);

        FluentActions.Invoking(() => Save(document, Refusing)).Should().Throw<PdfSignatureInvalidationException>()
            .Which.Message.Should().StartWith($"The document is signed ({string.Join(", ", Enumerable.Repeat("a signature field written direct", 8))}{others}), and");
    }

    [Theory]
    [InlineData("/UR3")]
    [InlineData("/UR")]
    public void Usage_rights_a_change_withdraws_are_reported_once_in_an_update(string key)
    {
        using var document = new PdfReader().Open(Rights(key, "/ByteRange [0 1 2 3]"));
        Mark(document);

        var (result, _) = Save(document, Update);

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.UsageRightsBroken).Which.Message.Should().Be(
            "The document changed (marks on its pages), and it grants usage rights for the file it was: Adobe Reader withdraws them from the one written.");
        result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.ChangedAfterSignature, "the signature is there for the rights alone");
        FluentActions.Invoking(() => Save(document, Refusing)).Should().Throw<PdfSignatureInvalidationException>().WithMessage($"*(/Perms {key})*");
    }

    [Theory]
    [InlineData("/UR3")]
    [InlineData("/UR")]
    public void Usage_rights_a_rewrite_breaks_as_a_signature_are_not_said_twice(string key)
    {
        using var document = new PdfReader().Open(Rights(key, "/ByteRange [0 1 2 3]"));
        Mark(document);

        var (result, _) = Save(document, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });

        result.Diagnostics.Should().ContainSingle(report => report.Code == PdfDiagnosticCode.WriteSignatureInvalidated).Which.Message.Should().Contain($"/Perms {key}");
        result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.UsageRightsBroken);
    }

    [Fact]
    public void A_certification_that_grants_usage_rights_too_is_named_among_the_signatures()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "2", catalogEntries: "/Perms << /DocMDP 5 0 R /UR3 5 0 R >> "));
        var field = ((PdfDictionary)document.GetObject(6)).Clone();
        field.Set(PdfName.Get("V"), new PdfString("Ada"u8.ToArray()));
        document.SetObject(new PdfObjectId(6), field);

        Save(document, Update).Result.Report.Entries.Select(entry => entry.Code)
            .Should().Equal(PdfOperationCode.ChangedAfterSignature, PdfOperationCode.UsageRightsBroken);
    }

    [Fact]
    public void What_a_save_would_break_is_told_under_a_policy_that_refuses_the_document()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "1"));
        Mark(document);
        var monitor = default(OperationMonitor);

        document.WouldBreakSignatures(Refusing, ref monitor).Should().ContainSingle();
    }

    [Fact]
    public void Usage_rights_that_signed_no_bytes_are_reported_by_a_rewrite_that_changes_the_document()
    {
        // The usage rights of PDF 1.5 need no /ByteRange: they are checked over the objects.
        using var document = new PdfReader().Open(Rights("/UR", string.Empty));

        Save(document, PdfSaveOptions.Default).Result.Report.Entries.Should().BeEmpty("nothing changed");
        document.Require(4, "nothing");
        Save(document, PdfSaveOptions.Default).Result.Report.Entries.Should().BeEmpty("a change set that holds no change is none");
        Mark(document);
        Save(document, PdfSaveOptions.Default).Result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.UsageRightsBroken);
    }

    [Theory]
    [InlineData("marks", true)]
    [InlineData("a drawing", true)]
    [InlineData("geometry", true)]
    [InlineData("turned", true)]
    [InlineData("information", false)]
    public void A_change_of_a_dynamic_forms_pages_is_reported_as_one_of_a_placeholder(string kind, bool reported)
    {
        foreach (var options in (PdfSaveOptions[])[Update, PdfSaveOptions.Default])
        {
            using var document = new PdfReader().Open(SignedFiles.Builder("/NeedsRendering true").BuildClassic(1));
            Changes[kind].Change(document);

            Save(document, options).Result.Report.Entries.Count(entry => entry.Code == PdfOperationCode.XfaPlaceholderChanged).Should().Be(reported ? 1 : 0);
        }
    }

    [Fact]
    public void A_page_of_a_signed_document_is_drawn_without_its_signature_whatever_the_policy()
    {
        using var signed = new PdfReader().Open(SignedHistory.Signed());

        foreach (var options in (PdfSaveOptions[])[Update, Refusing, Refusing with { Mode = PdfSaveMode.FullRewrite }])
        {
            using var document = new PdfReader().Open(ImposedDocument.Of(1));
            new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().Page(signed).Build());

            var (result, bytes) = Save(document, options);

            result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.ChangedAfterSignature);
            result.Diagnostics.Contains(PdfDiagnosticCode.WriteSignatureInvalidated).Should().BeFalse();
            using var saved = new PdfReader().Open(bytes);
            saved.GetSignatures().Should().BeEmpty();
        }
    }

    [Fact]
    public void A_static_form_has_no_placeholder()
    {
        using var document = new PdfReader().Open(SignedFiles.Builder("/NeedsRendering false").BuildClassic(1));
        Mark(document);

        Save(document, Update).Result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.XfaPlaceholderChanged);
    }

    [Fact]
    public void Pages_moved_or_removed_are_said_to_be()
    {
        foreach (var change in (Action<PdfDocument>[])[document => document.Pages.Move((PdfPageIndex)0, (PdfPageIndex)1), document => document.Pages.RemoveAt((PdfPageIndex)1)])
        {
            var file = SignedFiles.Builder()
                .WithObject(2, "<< /Type /Pages /Kids [3 0 R 6 0 R] /Count 2 >>")
                .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] >>")
                .WithObject(6, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>").BuildClassic(1);
            using var document = new PdfReader().Open(file);
            change(document);

            Save(document, Update).Result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ChangedAfterSignature)
                .Which.Message.Should().StartWith("The document changed (its pages moved, turned, added or removed) after");
        }
    }

    [Fact]
    public void A_copy_of_pages_follows_the_policy_of_its_save()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed());
        var refusing = new PdfSaveOptions { Signatures = PdfSignaturePolicy.RefuseSignedDocuments };

        FluentActions.Invoking(() => document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0], refusing)).Should().Throw<PdfSignatureInvalidationException>()
            .WithMessage("*PdfSignaturePolicy.RefuseSignedDocuments*");
        FluentActions.Invoking(() => new PdfAssembler(options => options.SaveWith(save => save.RefuseSignedDocuments())).Analyze([PdfAssemblyPart.FromDocument(document)])).Should().Throw<PdfSignatureInvalidationException>();
        FluentActions.Invoking(() => new PdfSplitter(options => options.SplitByPageCount(1).SaveWith(save => save.RefuseSignedDocuments())).Analyze(document)).Should().Throw<PdfSignatureInvalidationException>();
        FluentActions.Invoking(() => new PdfImposer(options => options.SaveWith(save => save.RefuseSignedDocuments())).Analyze(document)).Should().Throw<PdfSignatureInvalidationException>();
        document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0], new PdfSaveOptions()).Report.Entries
            .Should().Contain(entry => entry.Code == PdfOperationCode.SignatureNotCarried);
    }

    [Fact]
    public void A_plan_another_assembler_made_follows_the_policy_of_the_one_that_writes_it()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed());
        var plan = new PdfAssembler().Analyze([PdfAssemblyPart.FromDocument(document)]);
        using var output = new MemoryStream();

        FluentActions.Invoking(() => new PdfAssembler(options => options.SaveWith(save => save.RefuseSignedDocuments())).Write(plan, output))
            .Should().Throw<PdfSignatureInvalidationException>();
        output.Length.Should().Be(0);
    }

    [Fact]
    public void Edits_put_back_after_a_failure_are_still_said()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed());
        Mark(document);

        document.RestoreChanges(document.MarkChanges());

        Save(document, Update).Result.Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.ChangedAfterSignature && entry.Message.Contains("(marks on its pages)"));
    }

    [Fact]
    public void A_copy_of_pages_leaves_usage_rights_out_whatever_the_policy()
    {
        using var document = new PdfReader().Open(Rights("/UR3", "/ByteRange [0 1 2 3]"));

        document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0], new PdfSaveOptions { Signatures = PdfSignaturePolicy.RefuseSignedDocuments }).Report.Entries
            .Should().ContainSingle(entry => entry.Code == PdfOperationCode.UsageRightsRemoved);
    }

    private static byte[] Rights(string key, string range) => new TestPdfBuilder()
        .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Perms << {key} 5 0 R >> >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
        .WithObject(5, $"<< /Type /Sig {range} >>")
        .BuildClassic(1);

    private static void Mark(PdfDocument document) => new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().Line("Exhibit 1").Build());

    private static (PdfSaveResult Result, byte[] Bytes) Save(PdfDocument document, PdfSaveOptions options)
    {
        using var output = new MemoryStream();
        return (document.Save(output, options), output.ToArray());
    }
}
