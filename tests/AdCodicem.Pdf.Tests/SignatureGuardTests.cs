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
    private static readonly PdfName SecurityStore = PdfName.Get("DSS");
    private static readonly PdfSaveOptions Update = new() { Mode = PdfSaveMode.Incremental };
    private static readonly PdfSaveOptions Insisting = new() { Mode = PdfSaveMode.Incremental, AllowInvalidatingSignatures = true };

    [Fact]
    public void An_info_edit_under_a_certification_that_allows_no_change_is_refused_and_nothing_is_written()
    {
        using var document = PdfDocument.Open(SignedHistory.Signed(docMdp: "1"));
        SetProducer(document, "Edited");
        using var output = new MemoryStream();

        var refusal = FluentActions.Invoking(() => document.Save(output, Update)).Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.FieldName.Should().Be("Signature1");
        refusal.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
        refusal.Message.Should().Contain("DocMDP permission of the signature field \"Signature1\"").And.Contain("Metadata").And.Contain("AllowInvalidatingSignatures");
        output.Length.Should().Be(0, "the guard refuses before the update writes a byte");
    }

    [Fact]
    public void An_insisted_update_is_written_and_each_permission_it_breaks_reported()
    {
        using var document = PdfDocument.Open(SignedHistory.Signed(docMdp: "1"));
        SetProducer(document, "Edited");
        using var output = new MemoryStream();

        var result = document.Save(output, Insisting);

        result.Diagnostics.Should().ContainSingle(report => report.Code == PdfDiagnosticCodes.WriteSignatureInvalidated)
            .Which.Message.Should().Contain("DocMDP permission of the signature field \"Signature1\"").And.Contain("as PdfSaveOptions.AllowInvalidatingSignatures allowed");
        using var written = PdfDocument.Open(output.ToArray());
        var signature = written.GetSignatures().Should().ContainSingle().Which;
        written.ClassifyChanges(signature).Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, "what the guard refused, the classification of the file written forbids");
    }

    [Fact]
    public void A_security_store_added_under_a_certification_that_allows_no_change_is_written()
    {
        using var document = PdfDocument.Open(SignedHistory.Signed(docMdp: "1"));
        var store = new PdfDictionary();
        store.Set(PdfName.Get("Certs"), new PdfArray());
        var catalog = document.Catalog!.Clone();
        catalog.Set(SecurityStore, document.AddObject(store));
        document.SetObject(new PdfObjectId(1, 0), catalog);
        using var output = new MemoryStream();

        var result = document.Save(output, Update);

        result.Diagnostics.Should().NotContain(report => report.Code == PdfDiagnosticCodes.WriteSignatureInvalidated);
        using var written = PdfDocument.Open(output.ToArray());
        written.ClassifyChanges(written.GetSignatures()[0]).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
    }

    [Theory]
    [InlineData("1", PdfSignaturePermissionKind.DocMdp)]
    [InlineData("2", null)]
    [InlineData("3", null)]
    public void A_field_filled_in_is_refused_under_a_certification_that_allows_no_fill(string docMdp, PdfSignaturePermissionKind? broken)
    {
        using var document = PdfDocument.Open(SignedHistory.Signed(docMdp: docMdp));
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
        using var document = PdfDocument.Open(SignedHistory.Signed(fieldLock: "/Action /Include /Fields [(Name)]"));
        FillName(document);

        var refusal = FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.Permission.Should().Be(PdfSignaturePermissionKind.FieldLock);
        refusal.FieldName.Should().Be("Signature1");
        refusal.Message.Should().Contain("field lock").And.Contain("to the field \"Name\"");
    }

    [Fact]
    public void An_approval_signature_that_declares_no_permission_lets_any_change_through()
    {
        using var document = PdfDocument.Open(SignedHistory.Signed());
        document.SetObject(new PdfObjectId(8, 0), new PdfDictionary());

        var result = document.Save(new MemoryStream(), Update);

        result.Diagnostics.Should().NotContain(report => report.Code == PdfDiagnosticCodes.WriteSignatureInvalidated);
    }

    [Fact]
    public void An_empty_change_set_is_never_refused()
    {
        using var document = PdfDocument.Open(SignedHistory.Signed(docMdp: "1"));

        var result = document.Save(new MemoryStream(), Update);

        result.ObjectsWritten.Should().Be(0);
    }

    [Fact]
    public void A_change_an_earlier_update_made_is_not_held_against_the_save()
    {
        // The earlier update already broke the certification with a new page content; the save adds a security store alone.
        var signed = SignedHistory.Signed(docMdp: "1");
        var broken = SignedHistory.Update(signed, $"7: {SignedHistory.Stream("BT /F1 12 Tf 72 700 Td (Other text) Tj ET")}");
        using var document = PdfDocument.Open(broken);
        var catalog = document.Catalog!.Clone();
        catalog.Set(SecurityStore, document.AddObject(new PdfDictionary()));
        document.SetObject(new PdfObjectId(1, 0), catalog);

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().NotThrow();
    }

    [Theory]
    [InlineData("remove")]
    [InlineData("info")]
    public void Taking_away_what_the_signed_revision_held_is_judged_too(string edit)
    {
        using var document = PdfDocument.Open(SignedHistory.Signed(docMdp: "3"));

        if (edit == "remove")
        {
            // A page's content stream freed: a change of the document, which no permission allows.
            document.RemoveObject(new PdfObjectId(7, 0));
        }
        else
        {
            // /Info taken out of the trailer frees the dictionary the signed revision named: a change of the metadata alone.
            document.SetInfo(null);
        }

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().Throw<PdfSignatureInvalidationException>()
            .Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
    }

    [Fact]
    public void An_object_written_again_identical_breaks_nothing()
    {
        using var document = PdfDocument.Open(SignedHistory.Signed(docMdp: "1"));
        document.SetObject(new PdfObjectId(8, 0), ((PdfDictionary)document.GetObject(8)).Clone());

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().NotThrow();
    }

    [Fact]
    public void A_signature_whose_history_cannot_be_relied_on_refuses_nothing()
    {
        // The startxref points one byte off: the index is rebuilt, the history is no file's own, and the change goes unjudged.
        var bytes = SignedHistory.Signed(docMdp: "1");
        var text = Encoding.Latin1.GetString(bytes);
        var at = text.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
        bytes[at + 1] = (byte)(bytes[at + 1] == (byte)'9' ? '8' : bytes[at + 1] + 1);
        using var document = PdfDocument.Open(bytes);
        SetProducer(document, "Edited");

        document.GetRevisions().IsReliable.Should().BeFalse();
        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().NotThrow();
    }

    [Fact]
    public void A_full_rewrite_names_no_field_and_no_permission()
    {
        // An edit the guard would refuse for the certification's permission: a full rewrite refuses for the bytes, as before.
        using var document = PdfDocument.Open(SignedHistory.Signed(docMdp: "1"));
        SetProducer(document, "Edited");

        var refusal = FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.FieldName.Should().BeNull();
        refusal.Permission.Should().BeNull();
    }

    [Fact]
    public void The_check_m05_m06_and_m09_make_gives_each_signature_the_change_set_breaks()
    {
        using var document = PdfDocument.Open(SignedHistory.Signed(docMdp: "2"));
        document.SetObject(new PdfObjectId(8, 0), new PdfDictionary());
        var monitor = default(OperationMonitor);

        var broken = document.WouldBreakSignatures(document.Changes, ref monitor);

        broken.Should().ContainSingle().Which.Changes.Should().Contain(change => change.Id.Number == 8 && change.BrokenPermission == PdfSignaturePermissionKind.DocMdp);
        document.WouldBreakSignatures(null, ref monitor).Should().BeEmpty();
    }

    [Fact]
    public void The_edits_are_set_against_the_signed_revision_containers_by_what_they_hold()
    {
        // Object 10 is an object stream in the signed revision: an object put in its place is added; font 8 turned into an
        // object stream is freed, as comparing revisions treats containers. Object 11 is new, 7 removed, 9 written again.
        var container = "<< /Type /ObjStm /N 0 /First 0 /Length 0 >>\\nstream\\n\\nendstream";
        using var document = PdfDocument.Open(SignedHistory.Signed(extraObjects: "10: " + container));
        using var older = document.GetRevisions().Revisions[0].Open();
        var objectStream = new PdfDictionary();
        objectStream.Set(PdfName.Type, PdfName.Get("ObjStm"));
        document.SetObject(new PdfObjectId(8, 0), new PdfStream(objectStream, PdfStreamData.FromMemory(ReadOnlyMemory<byte>.Empty)));
        document.SetObject(new PdfObjectId(10, 0), new PdfDictionary());
        var added = document.AddObject(new PdfDictionary());
        document.RemoveObject(new PdfObjectId(7, 0));
        document.SetObject(new PdfObjectId(9, 0), ((PdfDictionary)document.GetObject(9)).Clone());

        var diff = SignatureGuard.Pending(document.Changes!, older, document);

        diff.Added.Should().Equal(new PdfObjectId(10, 0), added.Id);
        diff.Freed.Should().Equal(new PdfObjectId(7, 0), new PdfObjectId(8, 0));
        diff.Changed.Should().BeEmpty();
        diff.RewrittenUnchanged.Should().Equal(new PdfObjectId(9, 0));
    }

    [Fact]
    public void A_container_set_where_the_signed_revision_held_one_is_compared_by_what_it_holds()
    {
        var container = "<< /Type /ObjStm /N 0 /First 0 /Length 0 >>\\nstream\\n\\nendstream";
        using var document = PdfDocument.Open(SignedHistory.Signed(extraObjects: "10: " + container));
        using var older = document.GetRevisions().Revisions[0].Open();
        var objectStream = new PdfDictionary();
        objectStream.Set(PdfName.Type, PdfName.Get("ObjStm"));
        document.SetObject(new PdfObjectId(10, 0), new PdfStream(objectStream, PdfStreamData.FromMemory(ReadOnlyMemory<byte>.Empty)));

        SignatureGuard.Pending(document.Changes!, older, document).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void A_signature_whose_coverage_is_undecidable_refuses_nothing()
    {
        // A signature dictionary longer than an object may be: where its /Contents ends is not read, and the change is not judged.
        var bytes = SignedHistory.Signed("1", contents: $"<{new string('A', 2 * SignatureBytes.InitialWindow)}>");
        using var document = PdfDocument.Open(bytes, new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = SignatureBytes.InitialWindow } });
        SetProducer(document, "Edited");

        document.GetSignatures().Single().Coverage.Should().Be(PdfSignatureCoverage.Undecidable);
        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().NotThrow();
    }

    [Fact]
    public void Each_permission_a_signature_loses_is_reported_once_however_many_changes_break_it()
    {
        using var document = PdfDocument.Open(SignedHistory.Signed(docMdp: "1"));
        document.SetObject(new PdfObjectId(8, 0), new PdfDictionary());
        FillName(document);

        var result = document.Save(new MemoryStream(), Insisting);

        result.Diagnostics.Should().ContainSingle(report => report.Code == PdfDiagnosticCodes.WriteSignatureInvalidated);
    }

    [Fact]
    public void An_encrypted_signed_document_is_refused_for_its_encryption_not_judged()
    {
        const string File = "vendor/pikepdf/livecycle-dod-dd293-aes128-xfa.pdf";
        using var document = PdfDocument.Open(Corpus.PathOf(File), new PdfReaderOptions { ThrowOnEncrypted = false });
        document.SetObject(document.AddObject(new PdfDictionary()).Id, new PdfDictionary());

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().Throw<PdfEncryptedException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_update_with_no_edit_reads_no_signature(bool refusedEdit)
    {
        // An edit refused once the change set exists leaves it empty: AddObject's scan of the numbers the file names meets an
        // array nested past the depth allowed, and the document throws on a limit.
        using var document = PdfDocument.Open(
            SignedHistory.Signed(docMdp: "1", extraObjects: "10: [[[[[[20 0 R]]]]]]"),
            new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxNestingDepth = 4 } });

        if (refusedEdit)
        {
            FluentActions.Invoking(() => document.AddObject(new PdfDictionary())).Should().Throw<PdfLimitExceededException>();
            document.Changes.Should().NotBeNull().And.Match<PdfChangeSet>(changes => changes.IsEmpty);
        }

        var reports = new ProgressRecorder();

        _ = document.Save(new MemoryStream(), Update, reports);

        reports.Reports.Should().NotContain(report => report.Stage == PdfProgressStage.Enumerating, "an empty change set is judged without reading anything");
    }

    [Fact]
    public void An_encrypted_certified_document_is_refused_for_its_encryption_whatever_the_change()
    {
        // Canada's IMM 1344 form, certified (DocMDP 2) and encrypted: its page tree replaced is a change the certification
        // forbids, which the guard does not judge on ciphertext; the save refuses the encryption.
        const string File = "remote/canada/livecycle-es10-ircc-imm1344-certified-dynamic-xfa.pdf";
        Assert.SkipUnless(Corpus.Paths.Contains(File), $"{File} is a remote document this machine did not fetch");
        using var document = PdfDocument.Open(Corpus.PathOf(File), new PdfReaderOptions { ThrowOnEncrypted = false });
        document.SetObject(((PdfReference)document.Catalog!.GetRaw(PdfName.Pages)!).Id, new PdfDictionary());

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().Throw<PdfEncryptedException>();
    }

    [Fact]
    public void A_number_the_revision_freed_set_again_is_added_not_changed()
    {
        // Revision 1 frees font 8 and writes a new /Info; set against it, 8 set again is added, and /Info taken away frees
        // the dictionary revision 1 names, edited in the same change set, once.
        var bytes = SignedHistory.Update(SignedHistory.Signed(), "10: << /Producer (Second) >>", freed: [8], trailer: "/Info 10 0 R");
        using var document = PdfDocument.Open(bytes);
        using var older = document.GetRevisions().Revisions[1].Open();
        document.SetObject(new PdfObjectId(8, 0), new PdfDictionary());
        document.SetObject(new PdfObjectId(10, 0), new PdfDictionary());
        document.SetInfo(null);

        var diff = SignatureGuard.Pending(document.Changes!, older, document);

        diff.Added.Should().Equal(new PdfObjectId(8, 0));
        diff.Changed.Should().Equal(new PdfObjectId(10, 0));
        diff.Freed.Should().BeEmpty("the dictionary /Info named is in the change set already");
    }

    [Fact]
    public void An_info_the_revision_names_but_freed_is_not_freed_again()
    {
        // Revision 1's trailer names /Info 9, which it frees: taking /Info away frees nothing the revision defines.
        var bytes = SignedHistory.Update(SignedHistory.Signed(), "10: << /Producer (Second) >>", freed: [9]);
        using var document = PdfDocument.Open(bytes);
        using var older = document.GetRevisions().Revisions[1].Open();
        document.SetInfo(null);

        SignatureGuard.Pending(document.Changes!, older, document).Freed.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_guard_the_signed_revision_reaches_is_reported_in_the_documents_diagnostics(bool differs)
    {
        // Object 10 is longer than an object may be: the guard reads the signed revision's copy to compare the edit with it,
        // the view's reader cuts it, and the report is the document's.
        var big = new string('A', 3 * SignatureBytes.InitialWindow);
        using var document = PdfDocument.Open(
            SignedHistory.Signed(docMdp: "2", extraObjects: $"10: << /Big ({big}) >>"),
            new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 2 * SignatureBytes.InitialWindow } });
        var edit = new PdfDictionary();

        if (differs)
        {
            // Unlike what the cut copy reads as: the edit is classified, and the report made after.
            edit.Set(PdfName.Get("Other"), PdfInteger.Create(1));
        }

        document.SetObject(new PdfObjectId(10, 0), edit);
        var monitor = default(OperationMonitor);

        _ = document.WouldBreakSignatures(document.Changes, ref monitor);

        document.Diagnostics.Should().Contain(report => report.Code == PdfDiagnosticCodes.LimitObject);
    }

    [Fact]
    public async Task An_asynchronous_save_delivers_the_refusal_in_its_task()
    {
        using var document = PdfDocument.Open(SignedHistory.Signed(docMdp: "1"));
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
        using var document = PdfDocument.Open(SignedHistory.Signed(docMdp: "1"));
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
        using var document = PdfDocument.Open(SignedHistory.Signed(docMdp: "1"));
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
        using var document = PdfDocument.Open(SignedHistory.Signed(docMdp: "2"));
        FillName(document);
        document.SetObject(new PdfObjectId(8, 0), new PdfDictionary());

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().Throw<PdfSignatureInvalidationException>()
            .Which.Message.Should().Contain("object 8 0 R defined again, a change of class Other").And.Contain("signatures whose permissions it breaks: 1");
    }

    [Fact]
    public void A_certification_no_field_holds_is_named_by_its_dictionary()
    {
        // The catalog, direct in the trailer, holds no form: the certification is the one /Perms names, signature dictionary 5.
        using var document = PdfDocument.Open(SignedHistory.Signed(docMdp: "1", root: "<< /Type /Catalog /Pages 2 0 R /Perms << /DocMDP 5 0 R >> >>"));
        document.SetObject(new PdfObjectId(8, 0), new PdfDictionary());

        var refusal = FluentActions.Invoking(() => document.Save(new MemoryStream(), Update)).Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.FieldName.Should().BeNull();
        refusal.Message.Should().Contain("the DocMDP permission of the signature dictionary 5 0 R");
    }

    [Fact]
    public void An_info_taken_away_is_freed_in_number_order_among_the_objects_removed()
    {
        // /Info is 9: removed with 7 and 10, it is freed between them.
        using var document = PdfDocument.Open(SignedHistory.Signed(extraObjects: "10: << /Extra true >>"));
        using var older = document.GetRevisions().Revisions[0].Open();
        document.RemoveObject(new PdfObjectId(7, 0));
        document.RemoveObject(new PdfObjectId(10, 0));
        document.SetInfo(null);

        SignatureGuard.Pending(document.Changes!, older, document).Freed.Should().Equal(new PdfObjectId(7, 0), new PdfObjectId(9, 0), new PdfObjectId(10, 0));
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
}
