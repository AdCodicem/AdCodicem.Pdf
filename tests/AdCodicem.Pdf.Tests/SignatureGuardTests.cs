using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The write guard (M04 slice 9): an incremental update whose change set a signature's permissions forbid is refused, or
/// written and reported when the caller insists; one they allow, and an empty one, are written.
/// </summary>
public sealed class SignatureGuardTests
{
    [Fact]
    public void A_refusal_names_the_field_and_the_permission_it_was_given()
    {
        var whole = new PdfSignatureInvalidationException("m", "Signature1", PdfSignaturePermissionKind.FieldLock);
        var field = new PdfSignatureInvalidationException("m", "Signature1");
        var permission = new PdfSignatureInvalidationException("m", PdfSignaturePermissionKind.DocMdp);
        var none = new PdfSignatureInvalidationException("m");

        (whole.Message, whole.FieldName, whole.Permission).Should().Be(("m", "Signature1", PdfSignaturePermissionKind.FieldLock));
        (field.Message, field.FieldName, field.Permission).Should().Be(("m", "Signature1", null));
        (permission.Message, permission.FieldName, permission.Permission).Should().Be(("m", null, PdfSignaturePermissionKind.DocMdp));
        (none.Message, none.FieldName, none.Permission).Should().Be(("m", null, null));
        FluentActions.Invoking(() => new PdfSignatureInvalidationException("m", (string)null!)).Should().Throw<ArgumentNullException>();
    }

    private static readonly PdfName SecurityStore = PdfName.Get("DSS");
    private static readonly PdfSaveOptions Update = new() { Mode = PdfSaveMode.Incremental };
    private static readonly PdfSaveOptions Insisting = new() { Mode = PdfSaveMode.Incremental, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures };

    // One load at a time: a stream whose /Length is indirect has its length's load cut, reported once a reader, at the first
    // object it cut. Every update reads the document's own objects first (GetNamedNumbers), so stream 10, length 11, spends the
    // document's report on object 11; stream 12, length 13, is read by one of the guard's views alone, whose report names 13.
    private static readonly PdfReaderOptions OneLoad = new() { Limits = new PdfReaderLimits { MaxNestedLoads = 1 } };
    private const string IndirectLengths = "10: << /Length 11 0 R >>\\nstream\\nabcd\\nendstream\n11: 4\n12: << /Length 13 0 R >>\\nstream\\nefgh\\nendstream\n13: 4";

    [Fact]
    public void An_info_edit_under_a_certification_that_allows_no_change_is_refused_and_nothing_is_written()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "1"));
        SetProducer(document, "Edited");
        using var output = new MemoryStream();

        var refusal = FluentActions.Invoking(() => document.Save(output, Update)).Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.FieldName.Should().Be("Signature1");
        refusal.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
        refusal.Message.Should().Contain("DocMDP permission of the signature dictionary 5 0 R").And.Contain("Metadata").And.Contain("AllowInvalidatingSignatures");
        output.Length.Should().Be(0, "the guard refuses before the update writes a byte");
    }

    [Fact]
    public void An_insisted_update_is_written_and_each_permission_it_breaks_reported()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "1"));
        SetProducer(document, "Edited");
        using var output = new MemoryStream();

        var result = document.Save(output, Insisting);

        result.Diagnostics.Should().ContainSingle(report => report.Code == PdfDiagnosticCode.WriteSignatureInvalidated)
            .Which.Message.Should().Contain("DocMDP permission of the signature dictionary 5 0 R").And.Contain("as PdfSignaturePolicy.AllowInvalidatingSignatures allowed");
        using var written = new PdfReader().Open(output.ToArray());
        var signature = written.GetSignatures().Should().ContainSingle().Which;
        written.ClassifyChanges(signature).Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, "what the guard refused, the classification of the file written forbids");
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData(null, false)]
    public void A_revision_held_in_a_temporary_file_is_judged_as_one_held_in_memory(string? docMdp, bool refused)
    {
        using var directory = new TempDirectory();
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: docMdp));
        _ = document.Attachments.Add(new PdfAttachmentSpec("data.bin", () => new MemoryStream(new byte[200_000])) { Compress = false });
        using var output = new MemoryStream();
        var spilled = Update with { IncrementalMemoryLimit = 0, TemporaryDirectory = directory.Path };

        if (refused)
        {
            FluentActions.Invoking(() => document.Save(output, spilled)).Should().Throw<PdfSignatureInvalidationException>()
                .Which.Message.Should().Contain("DocMDP permission of the signature dictionary 5 0 R");
            output.Length.Should().Be(0, "the guard refuses before the update writes a byte");
        }
        else
        {
            _ = document.Save(output, spilled);
            using var held = new MemoryStream();
            _ = document.Save(held, Update with { IncrementalMemoryLimit = null });
            output.ToArray().Should().Equal(held.ToArray());
        }

        Directory.GetFiles(directory.Path).Should().BeEmpty();
    }

    [Fact]
    public void A_security_store_added_under_a_certification_that_allows_no_change_is_written()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "1"));
        var store = new PdfDictionary();
        store.Set(PdfName.Get("Certs"), new PdfArray());
        var catalog = document.Catalog!.Clone();
        catalog.Set(SecurityStore, document.AddObject(store));
        document.SetObject(new PdfObjectId(1, 0), catalog);
        using var output = new MemoryStream();

        var result = document.Save(output, Update);

        result.Diagnostics.Should().NotContain(report => report.Code == PdfDiagnosticCode.WriteSignatureInvalidated);
        using var written = new PdfReader().Open(output.ToArray());
        written.ClassifyChanges(written.GetSignatures()[0]).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
    }

    [Theory]
    [InlineData("1", PdfSignaturePermissionKind.DocMdp)]
    [InlineData("2", null)]
    [InlineData("3", null)]
    public void A_field_filled_in_is_refused_under_a_certification_that_allows_no_fill(string docMdp, PdfSignaturePermissionKind? broken)
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: docMdp));
        FillName(document);
        using var output = new MemoryStream();

        var save = FluentActions.Invoking(() => document.Save(output, Update));

        if (broken is null)
        {
            save.Should().NotThrow();
        }
        else
        {
            save.Should().Throw<PdfSignatureInvalidationException>().Which.Permission.Should().Be(broken);
        }
    }

    [Fact]
    public void A_field_a_lock_names_filled_in_is_refused_for_the_lock()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(fieldLock: "/Action /Include /Fields [(Name)]"));
        FillName(document);

        var refusal = FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.Permission.Should().Be(PdfSignaturePermissionKind.FieldLock);
        refusal.FieldName.Should().Be("Signature1");
        refusal.Message.Should().Contain("field lock").And.Contain("object 6 0 R defined again, a change of class FormFill to a form field");
    }

    [Fact]
    public void An_approval_signature_that_declares_no_permission_lets_any_change_through()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed());
        document.SetObject(new PdfObjectId(8, 0), new PdfDictionary());

        var result = document.Save(new MemoryStream(), Update);

        result.Diagnostics.Should().NotContain(report => report.Code == PdfDiagnosticCode.WriteSignatureInvalidated);
    }

    [Fact]
    public void An_empty_change_set_is_never_refused()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "1"));

        var result = document.Save(new MemoryStream(), Update);

        result.ObjectsWritten.Should().Be(0);
    }

    [Fact]
    public void A_change_an_earlier_update_made_is_not_held_against_the_save()
    {
        // The earlier update already broke the certification with a new page content; the save adds a security store alone.
        var signed = SignedHistory.Signed(docMdp: "1");
        var broken = SignedHistory.Update(signed, $"7: {SignedHistory.Stream("BT /F1 12 Tf 72 700 Td (Other text) Tj ET")}");
        using var document = new PdfReader().Open(broken);
        var catalog = document.Catalog!.Clone();
        catalog.Set(SecurityStore, document.AddObject(new PdfDictionary()));
        document.SetObject(new PdfObjectId(1, 0), catalog);

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().NotThrow();
        ShouldRefuseFont(broken);
    }

    [Theory]
    [InlineData("remove")]
    [InlineData("info")]
    public void Taking_away_what_the_signed_revision_held_is_judged_too(string edit)
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "3"));

        if (edit == "remove")
        {
            // A page's content stream freed: a change of the document, which no permission allows.
            document.RemoveObject(new PdfObjectId(7, 0));
        }
        else
        {
            // /Info taken out of the trailer frees the dictionary the signed revision named: a change of the metadata alone.
            document.RemoveInfo();
        }

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().Throw<PdfSignatureInvalidationException>()
            .Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
    }

    [Fact]
    public void An_object_written_again_identical_breaks_nothing()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "1"));
        document.SetObject(new PdfObjectId(8, 0), ((PdfDictionary)document.GetObject(8)).Clone());

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().NotThrow();
        ShouldRefuseFont(SignedHistory.Signed(docMdp: "1"));
    }

    [Fact]
    public void A_signature_whose_history_cannot_be_relied_on_refuses_nothing()
    {
        // The startxref points one byte off: the index is rebuilt, the history is no file's own, and the change goes unjudged.
        var bytes = SignedHistory.Signed(docMdp: "1");
        var text = Encoding.Latin1.GetString(bytes);
        var at = text.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
        bytes[at + 1] = (byte)(bytes[at + 1] == (byte)'9' ? '8' : bytes[at + 1] + 1);
        using var document = new PdfReader().Open(bytes);
        SetProducer(document, "Edited");

        document.GetRevisions().IsReliable.Should().BeFalse();
        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().NotThrow();
    }

    [Fact]
    public void A_full_rewrite_names_no_field_and_no_permission()
    {
        // An edit the guard would refuse for the certification's permission: a full rewrite refuses for the bytes, as before.
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "1"));
        SetProducer(document, "Edited");

        var refusal = FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.FieldName.Should().BeNull();
        refusal.Permission.Should().BeNull();
    }

    [Fact]
    public void The_check_m05_m06_and_m09_make_gives_each_signature_the_change_set_breaks()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "2"));
        document.SetObject(new PdfObjectId(8, 0), new PdfDictionary());
        var monitor = default(OperationMonitor);

        var broken = document.WouldBreakSignatures(null, ref monitor);

        broken.Should().ContainSingle().Which.Changes.Should().Contain(change => change.Id.Number == 8 && change.BrokenPermission == PdfSignaturePermissionKind.DocMdp);
        using var unchanged = new PdfReader().Open(SignedHistory.Signed(docMdp: "2"));
        unchanged.WouldBreakSignatures(null, ref monitor).Should().BeEmpty("an empty change set breaks nothing");
    }

    [Fact]
    public void A_signature_whose_coverage_is_undecidable_refuses_nothing()
    {
        // A signature dictionary longer than an object may be: where its /Contents ends is not read, and the change is not judged.
        var bytes = SignedHistory.Signed("1", contents: $"<{new string('A', 2 * SignatureBytes.InitialWindow)}>");
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = SignatureBytes.InitialWindow } }).Open(bytes);
        SetProducer(document, "Edited");

        document.GetSignatures().Single().Coverage.Should().Be(PdfSignatureCoverage.Undecidable);
        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().NotThrow();
    }

    [Fact]
    public void Each_permission_a_signature_loses_is_reported_once_however_many_changes_break_it()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "1"));
        document.SetObject(new PdfObjectId(8, 0), new PdfDictionary());
        FillName(document);

        var result = document.Save(new MemoryStream(), Insisting);

        result.Diagnostics.Should().ContainSingle(report => report.Code == PdfDiagnosticCode.WriteSignatureInvalidated);
    }

    [Fact]
    public void An_encrypted_signed_document_is_refused_for_its_encryption_not_judged()
    {
        const string File = "vendor/pikepdf/livecycle-dod-dd293-aes128-xfa.pdf";
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf(File));
        document.SetObject(document.AddObject(new PdfDictionary()).Id, new PdfDictionary());

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().Throw<PdfEncryptedException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_update_with_no_edit_and_no_version_asked_reads_no_signature(bool refusedEdit)
    {
        // An edit refused once the change set exists leaves it empty: AddObject's scan of the numbers the file names meets an
        // array nested past the depth allowed, and the document throws on a limit. The update copies the file, writing no
        // revision, so nothing is judged; one that raises the version is (#758, CorpusSignatureTests).
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxNestingDepth = 4 } }).Open(
            SignedHistory.Signed(docMdp: "1", extraObjects: "10: [[[[[[20 0 R]]]]]]"));

        if (refusedEdit)
        {
            FluentActions.Invoking(() => document.AddObject(new PdfDictionary())).Should().Throw<PdfLimitExceededException>();
            document.Changes.Should().NotBeNull().And.Match<PdfChangeSet>(changes => changes.IsEmpty);
        }

        var reports = new ProgressRecorder();

        var result = document.Save(new MemoryStream(), Update, reports);

        reports.Reports.Should().NotContain(report => report.Stage == PdfProgressStage.Enumerating, "nothing is judged");
        result.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.WriteSignatureInvalidated);
    }

    [Fact]
    public void An_update_with_no_edit_under_the_files_own_version_copies_the_file_and_refuses_nothing()
    {
        // A version asked that the file already declares writes no revision: the signatures are listed, since only the save
        // resolves the version, and the file is copied as it is (#758).
        var signed = SignedHistory.Signed(docMdp: "1");
        using var document = new PdfReader().Open(signed);
        using var output = new MemoryStream();

        var result = document.Save(output, Update with { Version = PdfOutputVersion.Pdf17 });

        output.ToArray().Should().Equal(signed);
        result.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.WriteSignatureInvalidated);
    }

    [Fact]
    public void An_encrypted_certified_document_is_refused_for_its_encryption_whatever_the_change()
    {
        // Canada's IMM 1344 form, certified (DocMDP 2) and encrypted: its page tree replaced is a change the certification
        // forbids, which the guard does not judge on ciphertext; the save refuses the encryption.
        const string File = "remote/canada/livecycle-es10-ircc-imm1344-certified-dynamic-xfa.pdf";
        Assert.SkipUnless(Corpus.Paths.Contains(File), $"{File} is a remote document this machine did not fetch");
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf(File));
        document.SetObject(((PdfReference)document.Catalog!.GetRaw(PdfName.Pages)!).Id, new PdfDictionary());

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().Throw<PdfEncryptedException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_guard_the_signed_revision_reaches_is_reported_in_the_documents_diagnostics(bool differs)
    {
        // Object 10 is longer than an object may be: the guard reads the signed revision's copy to compare the edit with it,
        // the view's reader cuts it, and the report is the document's.
        var big = new string('A', 3 * SignatureBytes.InitialWindow);
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 2 * SignatureBytes.InitialWindow } }).Open(
            SignedHistory.Signed(docMdp: "2", extraObjects: $"10: << /Big ({big}) >>"));
        var edit = new PdfDictionary();

        if (differs)
        {
            // Unlike what the cut copy reads as: the edit is classified, and the report made after.
            edit.Set(PdfName.Get("Other"), PdfInteger.Create(1));
        }

        document.SetObject(new PdfObjectId(10, 0), edit);
        var monitor = default(OperationMonitor);

        _ = document.WouldBreakSignatures(null, ref monitor);

        document.Diagnostics.Should().Contain(report => report.Code == PdfDiagnosticCode.LimitObject);
    }

    [Fact]
    public async Task An_asynchronous_save_delivers_the_refusal_in_its_task()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "1"));
        SetProducer(document, "Edited");

        var save = document.SaveAsync(new MemoryStream(), Update, cancellationToken: TestContext.Current.CancellationToken);

        save.IsFaulted.Should().BeTrue("the refusal is the task's, not thrown at the call");
        await FluentActions.Awaiting(() => save.AsTask()).Should().ThrowAsync<PdfSignatureInvalidationException>();
    }

    [Fact]
    public void A_save_started_from_a_saves_reporter_is_refused_before_the_guard_reads_anything()
    {
        // The history and the signatures are read and kept first, so that the save started while the first writes finds them
        // without an operation of their own that would refuse it: the save's own check must.
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "1"));
        SetProducer(document, "Edited");
        _ = document.GetSignatures(cancellationToken: TestContext.Current.CancellationToken);
        Exception? refused = null;
        var reporter = new CallbackProgress(stage =>
        {
            if (refused is null && stage == PdfProgressStage.Writing)
            {
                refused = Record.Exception(() => document.Save(new MemoryStream(), Update));
            }
        });

        _ = document.Save(new MemoryStream(), Insisting, reporter);

        refused.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("cannot start while");
    }

    private sealed class CallbackProgress(Action<PdfProgressStage> report) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => report(value.Stage);
    }

    [Fact]
    public async Task An_asynchronous_save_canceled_in_the_guard_ends_canceled()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "1"));
        SetProducer(document, "Edited");
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var save = document.SaveAsync(new MemoryStream(), Update, cancellationToken: cancellation.Token);

        save.IsCanceled.Should().BeTrue();
        await FluentActions.Awaiting(() => save.AsTask()).Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void The_refusal_names_the_first_change_that_breaks_a_permission_past_those_allowed()
    {
        // DocMDP 2: the field filled in, object 6, is allowed; the font redefined, object 8, is not.
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "2"));
        FillName(document);
        document.SetObject(new PdfObjectId(8, 0), new PdfDictionary());

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().Throw<PdfSignatureInvalidationException>()
            .Which.Message.Should().Contain("object 8 0 R defined again, a change of class Other").And.Contain("signatures whose permissions it breaks: 1");
    }

    [Fact]
    public void A_certification_no_field_holds_is_named_by_its_dictionary()
    {
        // The catalog, direct in the trailer, holds no form: the certification is the one /Perms names, signature dictionary 5.
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "1", root: "<< /Type /Catalog /Pages 2 0 R /Perms << /DocMDP 5 0 R >> >>"));
        document.SetObject(new PdfObjectId(8, 0), new PdfDictionary());

        var refusal = FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.FieldName.Should().BeNull();
        refusal.Message.Should().Contain("the DocMDP permission of the signature dictionary 5 0 R");
    }

    [Fact]
    public void A_certification_written_direct_in_the_catalog_is_named_as_a_signature()
    {
        // The certification's dictionary is direct in the catalog's /Perms: no field holds it, and it has no number of its own.
        const string Reference = "/Reference [<< /Type /SigRef /TransformMethod /DocMDP /TransformParams << /Type /TransformParams /P 1 /V /1.2 >> >>]";
        var bytes = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Perms << /DocMDP {SignedFiles.Dictionary(entries: Reference)} >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, SignedHistory.Page("[]"))
            .Stream(7, string.Empty, "BT /F1 12 Tf 72 700 Td (Signed text) Tj ET")
            .WithObject(8, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(SignedFiles.Cover(bytes, bytes.Length));
        document.SetObject(new PdfObjectId(8, 0), new PdfDictionary());

        document.GetSignatures().Should().ContainSingle().Which.Id.Should().BeNull();
        var refusal = FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.FieldName.Should().BeNull();
        refusal.Message.Should().Contain("the DocMDP permission of a signature");
    }

    [Fact]
    public void An_object_an_earlier_update_broke_the_certification_with_is_not_held_against_an_allowed_edit_of_it()
    {
        // DocMDP 3: revision 1 rotated page 3, which the certification forbids. The caller adds an annotation to page 3, which
        // it allows: the page differs from the signed one by its /Rotate as before, a permission it broke already.
        var rotated = SignedHistory.Update(SignedHistory.Signed(docMdp: "3"), $"3: {SignedHistory.Page().Replace(" >>", " /Rotate 90 >>", StringComparison.Ordinal)}");
        using var document = new PdfReader().Open(rotated);
        var note = new PdfDictionary();
        note.Set(PdfName.Type, PdfName.Get("Annot"));
        note.Set(PdfName.Get("Subtype"), PdfName.Get("Text"));
        note.Set(PdfName.Get("Rect"), new PdfArray([PdfInteger.Create(0), PdfInteger.Create(0), PdfInteger.Create(10), PdfInteger.Create(10)]));
        var added = document.AddObject(note);
        var page = ((PdfDictionary)document.GetObject(3)).Clone();
        ((PdfArray)page.GetRaw(PdfName.Get("Annots"))!).Add(added);
        document.SetObject(new PdfObjectId(3, 0), page);

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().NotThrow();
        ShouldRefuseFont(rotated);
    }

    [Fact]
    public void An_object_freed_again_that_an_earlier_update_freed_is_not_this_saves_change()
    {
        // DocMDP 3: revision 1 freed font 8; removing it again changes nothing the file does not already show.
        var freed = SignedHistory.Update(SignedHistory.Signed(docMdp: "3"), "10: << /Note true >>", freed: [8]);
        using var document = new PdfReader().Open(freed);
        document.RemoveObject(new PdfObjectId(8, 0));

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().NotThrow();
        using var control = new PdfReader().Open(freed);
        control.RemoveObject(new PdfObjectId(7, 0));
        FluentActions.Invoking(() => control.Save(new MemoryStream(), Update)).Should().Throw<PdfSignatureInvalidationException>("a page content freed is the save's own");
    }

    [Fact]
    public void A_metadata_edit_after_an_allowed_fill_is_not_alone()
    {
        // DocMDP 2: revision 1 filled in field 6, which it allows; the caller's /Info edit comes beside that fill, as the
        // classification of the file written sees it.
        var signed = SignedHistory.Signed(docMdp: "2");
        using var document = new PdfReader().Open(SignedHistory.Update(signed, $"6: {SignedHistory.TextField("/V (Ada) ")}"));
        SetProducer(document, "Edited");

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().NotThrow();
        using var alone = new PdfReader().Open(signed);
        SetProducer(alone, "Edited");
        FluentActions.Invoking(() => alone.Save(new MemoryStream(), Update)).Should().Throw<PdfSignatureInvalidationException>("the same edit with no fill beside it stands alone");
    }

    [Fact]
    public void A_signed_file_whose_index_is_repaired_after_opening_is_judged_as_any()
    {
        // Font 8's entry points one object early: reading it repairs the index, and the update then writes a whole section
        // with no /Prev, which read alone holds one revision. The revision the certification closes is the one read before.
        var bytes = SignedHistory.Signed(docMdp: "1");
        var text = Encoding.Latin1.GetString(bytes);
        var entry = (text.IndexOf("\n8 0 obj", StringComparison.Ordinal) + 1).ToString("D10", System.Globalization.CultureInfo.InvariantCulture) + " 00000 n";
        var at = text.IndexOf(entry, text.LastIndexOf("\nxref", StringComparison.Ordinal), StringComparison.Ordinal);
        Encoding.ASCII.GetBytes("0000000009").CopyTo(bytes, at);
        using var document = new PdfReader().Open(bytes);
        SetProducer(document, "Edited");
        _ = document.GetObject(8);

        document.Reader.WasRepaired.Should().BeTrue();
        document.GetSignatures()[0].Revision.Should().Be(0);
        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().Throw<PdfSignatureInvalidationException>()
            .Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
    }

    [Fact]
    public void The_check_judges_the_revision_the_saves_options_write()
    {
        // As a save under PDF 2.0 output writes an XMP packet of its own, the check under the same options judges it.
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "1"));
        _ = document.AddObject(new PdfDictionary());
        var monitor = default(OperationMonitor);

        document.WouldBreakSignatures(null, ref monitor).Should().BeEmpty("the edit alone breaks nothing");
        document.WouldBreakSignatures(new PdfSaveOptions { Version = PdfOutputVersion.Pdf20 }, ref monitor).Should().ContainSingle();
    }

    [Fact]
    public void The_metadata_an_update_writes_of_its_own_is_judged_with_its_edits()
    {
        // DocMDP 1 and PDF 2.0 output: the edit itself, an object nothing refers to, breaks nothing, but the update moves /Info's
        // /Producer into an XMP packet the catalog is written again to name, a change of the metadata alone.
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "1"));
        _ = document.AddObject(new PdfDictionary());
        var update = Update with { Version = PdfOutputVersion.Pdf20 };

        FluentActions.Invoking(() => document.Save(new MemoryStream(), update)).Should().Throw<PdfSignatureInvalidationException>()
            .Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);

        using var output = new MemoryStream();
        _ = document.Save(output, update with { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        using var written = new PdfReader().Open(output.ToArray());
        written.ClassifyChanges(written.GetSignatures()[0]).Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, "the guard judges what the classification of the file written judges");
    }

    [Fact]
    public void A_reporter_cannot_edit_the_document_while_the_guard_judges_the_revision()
    {
        // The signatures and the history are read first; the reporter is then called as the changes are classified, inside the
        // save, which refuses an edit.
        using var document = new PdfReader().Open(SignedHistory.Signed(docMdp: "1"));
        _ = document.GetSignatures();
        document.SetObject(new PdfObjectId(8, 0), new PdfDictionary());
        Exception? refused = null;
        var reporter = new CallbackProgress(stage =>
        {
            if (refused is null && stage == PdfProgressStage.Comparing)
            {
                refused = Record.Exception(() => document.SetObject(new PdfObjectId(7, 0), new PdfDictionary()));
            }
        });

        _ = document.Save(new MemoryStream(), Insisting, reporter);

        refused.Should().BeOfType<InvalidOperationException>();
    }

    [Fact]
    public void A_guard_the_signed_revision_reaches_in_its_page_content_is_reported_in_the_documents_diagnostics()
    {
        // /Info redefined: its class asks whether the signed page draws it, which the signed revision's view reads alone.
        using var document = new PdfReader(OneLoad).Open(
            SignedHistory.Signed(
                docMdp: "2",
                page: "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 7 0 R /Resources << /Font << /F1 8 0 R >> /XObject << /X1 12 0 R >> >> /Annots [4 0 R 6 0 R] >>",
                extraObjects: IndirectLengths));
        SetProducer(document, "Edited");
        var monitor = default(OperationMonitor);

        _ = document.WouldBreakSignatures(null, ref monitor);

        ViewCutObject13(document).Should().BeTrue();
    }

    [Fact]
    public void A_guard_the_file_with_the_revision_reaches_as_it_walks_its_pages_is_reported_in_the_documents_diagnostics()
    {
        // The edit links stream 12 into page 3's /Annots: only the file with the revision walks it.
        using var document = new PdfReader(OneLoad).Open(SignedHistory.Signed(docMdp: "2", extraObjects: IndirectLengths));
        var page = ((PdfDictionary)document.GetObject(3)).Clone();
        ((PdfArray)page.GetRaw(PdfName.Get("Annots"))!).Add(new PdfReference(new PdfObjectId(12, 0), document.ObjectSource));
        document.SetObject(new PdfObjectId(3, 0), page);
        var monitor = default(OperationMonitor);

        _ = document.WouldBreakSignatures(null, ref monitor);

        ViewCutObject13(document).Should().BeTrue();
    }

    [Fact]
    public void A_guard_the_newest_revision_reaches_through_what_the_edits_unlink_is_reported_in_the_documents_diagnostics()
    {
        // Revision 1 names stream 12 in /Info; the edit takes it out again: only the newest revision's view walks it.
        var input = SignedHistory.Update(SignedHistory.Signed(docMdp: "2", extraObjects: IndirectLengths), "9: << /Producer (Second) /Extra 12 0 R >>");
        using var document = new PdfReader(OneLoad).Open(input);
        var info = document.Info!.Clone();
        info.Remove(PdfName.Get("Extra"));
        document.SetInfo(info);
        var monitor = default(OperationMonitor);

        _ = document.WouldBreakSignatures(null, ref monitor);

        ViewCutObject13(document).Should().BeTrue();
    }

    [Fact]
    public void The_check_of_an_encrypted_document_finds_nothing_to_judge()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf("vendor/pikepdf/livecycle-dod-dd293-aes128-xfa.pdf"));
        _ = document.AddObject(new PdfDictionary());
        var monitor = default(OperationMonitor);

        document.WouldBreakSignatures(null, ref monitor).Should().BeEmpty("an encrypted document is refused for its encryption, not judged");
    }

    [Fact]
    public void The_check_refuses_options_no_update_can_be_written_under_whatever_the_document()
    {
        // No signature to judge: the options are refused all the same, as a save under them would be.
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .BuildClassic(1));
        _ = document.AddObject(new PdfDictionary());
        var monitor = default(OperationMonitor);

        FluentActions.Invoking(() => document.WouldBreakSignatures(new PdfSaveOptions { ObjectStreams = PdfObjectStreamMode.Generate }, ref monitor))
            .Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_guarded_update_canceled_at_each_of_its_checks_throws_and_the_next_writes_what_an_uninterrupted_one_writes(bool async)
    {
        // A signature below the newest revision: the guard classifies before the update and after it, each check swept.
        var input = SignedHistory.Update(SignedHistory.Signed(docMdp: "2"), $"6: {SignedHistory.TextField("/V (Ada) ")}");
        byte[] expected;
        long checks;

        using (var document = Edited(input))
        {
            expected = await Save(document, default, async);
            checks = document.Reader.LastOperationChecks;
        }

        for (var cancelAt = 1L; cancelAt <= checks; cancelAt++)
        {
            using var document = Edited(input);
            await FluentActions.Awaiting(async () => await Save(document, new OperationMonitor(null, default, cancelAt), async))
                .Should().ThrowAsync<OperationCanceledException>($"the update was canceled at its check {cancelAt}");
            (await Save(document, default, async)).Should().Equal(expected, $"an update canceled at check {cancelAt} leaves the document as it was");
        }

        static PdfDocument Edited(byte[] input)
        {
            var document = new PdfReader().Open(input);
            document.SetObject(new PdfObjectId(8, 0), new PdfDictionary());
            return document;
        }

        static async Task<byte[]> Save(PdfDocument document, OperationMonitor monitor, bool async)
        {
            using var output = new MemoryStream();

            if (async)
            {
                _ = await document.SaveUnderAsync(output, Insisting, monitor, TestContext.Current.CancellationToken);
            }
            else
            {
                _ = document.SaveUnder(output, Insisting, monitor);
            }

            return output.ToArray();
        }
    }

    private static bool ViewCutObject13(PdfDocument document) =>
        document.Diagnostics.Any(report => report.Code == PdfDiagnosticCode.LimitNestedLoads && report.Message.StartsWith("Object 13 ", StringComparison.Ordinal));

    /// <summary>The positive control of a test whose save is not refused: the font redefined in the same file is.</summary>
    private static void ShouldRefuseFont(byte[] file)
    {
        using var control = new PdfReader().Open(file);
        control.SetObject(new PdfObjectId(8, 0), new PdfDictionary());
        FluentActions.Invoking(() => control.Save(new MemoryStream(), Update)).Should().Throw<PdfSignatureInvalidationException>("the font redefined is the save's own");
    }

    private static void SetProducer(PdfDocument document, string producer)
    {
        var info = document.Info!.Clone();
        info.Set(PdfName.Get("Producer"), new PdfString(Encoding.ASCII.GetBytes(producer)));
        document.SetInfo(info);
    }

    private static void FillName(PdfDocument document)
    {
        var field = ((PdfDictionary)document.GetObject(6)).Clone();
        field.Set(PdfName.Get("V"), new PdfString("Ada"u8.ToArray()));
        document.SetObject(new PdfObjectId(6, 0), field);
    }

    [Fact]
    public void A_refusal_past_the_lock_checks_name_bound_says_the_fields_past_it_were_taken_as_locked()
    {
        // The update fills field 6, Name, numbered first: its 10 come first, and the eighth kid, which the update never
        // touches, now reads as locked (#775).
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 16 * 1024 } }).Open(
            KidsJudgedToTheByte(docMdp: null));
        var name = ((PdfDictionary)document.GetObject(6)!).Clone();
        name.Set(PdfName.Get("V"), new PdfString("Ada"u8.ToArray()));
        document.SetObject(new PdfObjectId(6, 0), name);

        var refusal = FluentActions.Invoking(() => document.Save(new MemoryStream(), Update))
            .Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.Message.Should().Contain("object 207 0 R").And.Contain("PdfReaderLimits.MaxObjectLength");
        var insisted = document.Save(new MemoryStream(), Insisting);
        insisted.Diagnostics.Should().Contain(report => report.Code == PdfDiagnosticCode.WriteSignatureInvalidated)
            .Which.Message.Should().Contain("PdfReaderLimits.MaxObjectLength");
    }

    [Fact]
    public void A_refusal_within_the_lock_checks_name_bound_says_nothing_of_it()
    {
        using var document = new PdfReader().Open(SignedHistory.Signed(fieldLock: "/Action /Include /Fields [(Name)]"));
        var name = ((PdfDictionary)document.GetObject(6)!).Clone();
        name.Set(PdfName.Get("V"), new PdfString("Ada"u8.ToArray()));
        document.SetObject(new PdfObjectId(6, 0), name);

        var refusal = FluentActions.Invoking(() => document.Save(new MemoryStream(), Update))
            .Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.Message.Should().Contain("field lock").And.NotContain("MaxObjectLength");
        document.Save(new MemoryStream(), Insisting).Diagnostics.Should().Contain(report => report.Code == PdfDiagnosticCode.WriteSignatureInvalidated)
            .Which.Message.Should().NotContain("MaxObjectLength");
    }

    [Fact]
    public void A_refusal_past_the_lock_checks_name_bound_for_a_certification_alone_says_nothing_of_it()
    {
        // The same kids past the bound under a certification allowing no change: the update replaces a font, which breaks
        // the certification alone, and no field lock reads as newly broken.
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 16 * 1024 } }).Open(
            KidsJudgedToTheByte(docMdp: "1"));
        document.SetObject(new PdfObjectId(8, 0), new PdfDictionary());

        var refusal = FluentActions.Invoking(() => document.Save(new MemoryStream(), Update))
            .Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
        refusal.Message.Should().NotContain("MaxObjectLength");
        document.Save(new MemoryStream(), Insisting).Diagnostics.Where(report => report.Code == PdfDiagnosticCode.WriteSignatureInvalidated)
            .Should().ContainSingle().Which.Message.Should().NotContain("MaxObjectLength");
    }

    [Fact]
    public void A_refusal_whose_lock_check_spent_its_name_bound_to_the_byte_says_nothing_of_it()
    {
        // The update fills Lock, which the lock names: its name costs 5 to make and 4 to look up, twice. Seven kids under a
        // parent of 1,164 bytes, filled before, cost 1,169 a name, twice each: 16,384 in all, the bound to the byte, which
        // the check spends and never passes.
        const int Kids = 7;
        var parent = new string('n', 1164);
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
            fieldLock: "/Action /Include /Fields [(Lock)]",
            root: "50 0 R",
            extraObjects: $"""
                50: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 100 0 R 150 0 R]")}
                100: << /T ({parent}) /Kids [{kids}] >>
                150: << /T (Lock) /FT /Tx /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /P 3 0 R >>
                {signedKids}
                """);
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 16 * 1024 } }).Open(
            SignedHistory.Update(signed, filledKids.ToString(), root: "50 0 R"));
        var locked = ((PdfDictionary)document.GetObject(150)!).Clone();
        locked.Set(PdfName.Get("V"), new PdfString("Ada"u8.ToArray()));
        document.SetObject(new PdfObjectId(150, 0), locked);

        var refusal = FluentActions.Invoking(() => document.Save(new MemoryStream(), Update))
            .Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.Message.Should().Contain("object 150 0 R").And.NotContain("MaxObjectLength");
        document.Diagnostics.Should().NotContain(report => report.Code == PdfDiagnosticCode.LimitObject);
    }

    /// <summary>
    /// 64 kids under a parent of 1,019 bytes, filled in a revision after a signature whose lock names another field — and,
    /// with <paramref name="docMdp"/>, a certification of that level: each kid's name costs 1,024 a revision, so a bound of
    /// 16 KB judges 8 kids, the eighth's signed name spending it to the byte.
    /// </summary>
    private static byte[] KidsJudgedToTheByte(string? docMdp)
    {
        const int Kids = 64;
        var parent = new string('n', 1019);
        var kids = string.Join(' ', Enumerable.Range(0, Kids).Select(index => $"{200 + index} 0 R"));
        var signedKids = new StringBuilder();
        var filledKids = new StringBuilder();

        for (var index = 0; index < Kids; index++)
        {
            var kid = $"<< /Parent 100 0 R /T (k{index}) /FT /Tx /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /P 3 0 R";
            signedKids.Append(System.Globalization.CultureInfo.InvariantCulture, $"{200 + index}: {kid} >>\n");
            filledKids.Append(System.Globalization.CultureInfo.InvariantCulture, $"{200 + index}: {kid} /V (filled) >>\n");
        }

        var perms = docMdp is null ? string.Empty : "/Perms << /DocMDP 5 0 R >> ";
        var signed = SignedHistory.Signed(
            docMdp,
            fieldLock: "/Action /Include /Fields [(Elsewhere)]",
            root: "50 0 R",
            extraObjects: $"""
                50: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 100 0 R]", entries: perms)}
                100: << /T ({parent}) /Kids [{kids}] >>
                {signedKids}
                """);
        return SignedHistory.Update(signed, filledKids.ToString(), root: "50 0 R");
    }

}
