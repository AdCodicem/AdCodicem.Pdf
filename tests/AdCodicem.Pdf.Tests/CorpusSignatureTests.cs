using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Every signed corpus document (M04), against what pyHanko says of each signature in the manifest
/// (<c>expect.signatures</c>, written by <c>build_corpus.py</c>, never by our reader): each signature listed, with its
/// field, its kind, its byte range, the revision it closes and its coverage — usage rights, which pyHanko does not read,
/// against the file's own <c>%%EOF</c> positions. Remote documents join on the nightly job.
/// </summary>
public sealed class CorpusSignatureTests
{
    public static TheoryData<string> SignedDocuments => [.. Corpus.PathsWhere(document => document.Expect.Signatures is { Length: > 0 })];

    [Theory]
    [MemberData(nameof(SignedDocuments))]
    public void Each_signature_covers_the_revision_pyhanko_says_it_covers(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(
            entry.Expect.IsUnsupportedIn(nameof(Each_signature_covers_the_revision_pyhanko_says_it_covers)),
            $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));
        var expected = entry.Expect.Signatures!;

        var ours = document.GetSignatures(cancellationToken: TestContext.Current.CancellationToken).ToList();

        ours.Should().HaveCount(expected.Length, $"{entry.Name} holds the signatures pyHanko lists");

        foreach (var signature in expected)
        {
            // Matched by kind and field; an encrypted document's field names are ciphertext, withheld, so its signatures
            // are matched by kind, in order.
            var match = ours.FirstOrDefault(candidate => candidate.Kind == Kind(signature.Kind)
                && (document.IsEncrypted || candidate.FieldName == signature.Field));
            match.Should().NotBeNull($"{entry.Name} lists {signature.Kind} {signature.Field}");
            ours.Remove(match!);
            var because = $"{entry.Name}: {signature.Field ?? signature.PermsKey}";

            if (signature.ByteRange is { } range)
            {
                match!.ByteRange.Should().Equal(range, because);
            }

            // A signature with no range of integers — a placeholder, a range pyHanko cannot read — closes no revision of ours
            // to compare.
            if (signature.Disagreement is { ClosesNone: true })
            {
                // pyHanko names a coverage the library holds closes no revision: a placeholder, a malformed range, a part.
                match!.Coverage.Should().BeOneOf([PdfSignatureCoverage.Placeholder, PdfSignatureCoverage.Malformed, PdfSignatureCoverage.Partial], because);
                match.Revision.Should().BeNull(because);
            }
            else if (signature.ExpectedCoverage is { } coverage)
            {
                match!.Coverage.Should().Be(Coverage(coverage), because);
                match.Revision.Should().Be(signature.ExpectedRevision, because);
            }
            else if (signature.ByteRange is null)
            {
                // The usage rights of PDF 1.5, /Perms /UR, need no byte range: none is not applicable (M04, the coverage table).
                PdfSignatureCoverage[] uncovered = signature.PermsKey == "UR"
                    ? [PdfSignatureCoverage.NotApplicable]
                    : [PdfSignatureCoverage.Placeholder, PdfSignatureCoverage.Malformed];
                match!.Coverage.Should().BeOneOf(uncovered, because);
            }

            // A range of integers pyHanko evaluates nothing of — a CMS it cannot parse — leaves no coverage to compare: the
            // range itself is held above.
        }
    }

    [Theory]
    [MemberData(nameof(SignedDocuments))]
    public void Changes_after_signing_are_classified_as_pyhanko_classifies_them(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(
            entry.Expect.IsUnsupportedIn(nameof(Changes_after_signing_are_classified_as_pyhanko_classifies_them)),
            $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));
        var token = TestContext.Current.CancellationToken;
        var last = document.GetRevisions(cancellationToken: token).Revisions.Count - 1;
        var ours = document.GetSignatures(cancellationToken: token).ToList();

        foreach (var signature in entry.Expect.Signatures!)
        {
            var match = ours.First(candidate => candidate.Kind == Kind(signature.Kind)
                && (document.IsEncrypted || candidate.FieldName == signature.Field));
            ours.Remove(match);
            var because = $"{entry.Name}: {signature.Field ?? signature.PermsKey}";

            var changes = document.ClassifyChanges(match, cancellationToken: token);

            if (document.IsEncrypted)
            {
                changes.NotAnalyzedReason.Should().Be(PdfNotAnalyzedReason.Encrypted, because);
                continue;
            }

            if (signature.ExpectedModificationLevel is not { } expected)
            {
                // pyHanko gives no level: a signature that closes no revision has none of ours either; one whose CMS pyHanko
                // cannot parse, which the library never reads, is still classified, with nothing to hold it to.
                if (match.Revision is null || signature.NotEvaluated is null)
                {
                    changes.Verdict.Should().Be(PdfChangeVerdict.NotAnalyzed, because);
                }

                continue;
            }

            ModificationLevels.Agree(changes, match.Revision == last, expected).Should().BeTrue(
                $"{because}: pyHanko gives {expected}, we classify {ModificationLevels.Of(changes, match.Revision == last)}: {Describe(changes)}");
        }
    }

    /// <summary>
    /// What the library must say of each crafted fixture of <c>documents/signed/</c> (#701): its verdict, and the class and
    /// broken permission of the change that decides it.
    /// </summary>
    public static TheoryData<string, string, PdfChangeVerdict, PdfChangeClass?, PdfSignaturePermissionKind?> CraftedChanges => new()
    {
        { "pyhanko-contract-certified-p2-filled-countersigned.pdf", "Certification", PdfChangeVerdict.AllowedChanges, PdfChangeClass.FormFill, null },
        { "pyhanko-contract-certified-p2-filled-countersigned.pdf", "Contreseing", PdfChangeVerdict.Intact, null, null },
        { "pyhanko-contract-certified-p1-dss-doc-timestamp.pdf", "Certification", PdfChangeVerdict.AllowedChanges, PdfChangeClass.DocumentTimestamp, null },
        { "pyhanko-contract-certified-p2-annotated.pdf", "Certification", PdfChangeVerdict.ForbiddenChanges, PdfChangeClass.Annotation, PdfSignaturePermissionKind.DocMdp },
        { "pyhanko-contract-certified-p3-annotated.pdf", "Certification", PdfChangeVerdict.AllowedChanges, PdfChangeClass.Annotation, null },
        { "pyhanko-contract-locked-field-changed.pdf", "Signature1", PdfChangeVerdict.ForbiddenChanges, PdfChangeClass.FormFill, PdfSignaturePermissionKind.FieldLock },
        { "pyhanko-contract-shadow-hide.pdf", "Certification", PdfChangeVerdict.ForbiddenChanges, PdfChangeClass.Other, PdfSignaturePermissionKind.DocMdp },
        { "pyhanko-contract-shadow-replace-font.pdf", "Certification", PdfChangeVerdict.ForbiddenChanges, PdfChangeClass.Other, PdfSignaturePermissionKind.DocMdp },
        { "pyhanko-contract-shadow-replace-field.pdf", "Certification", PdfChangeVerdict.AllowedChanges, PdfChangeClass.FormFill, null },
        { "pyhanko-contract-shadow-hide-and-replace.pdf", "Certification", PdfChangeVerdict.ForbiddenChanges, PdfChangeClass.Other, PdfSignaturePermissionKind.DocMdp },
        { "pyhanko-contract-incremental-saving-attack.pdf", "Signature1", PdfChangeVerdict.AllowedChanges, PdfChangeClass.Other, null },
        { "pyhanko-contract-signature-wrapping.pdf", "Signature1", PdfChangeVerdict.NotAnalyzed, null, null },
        { "pyhanko-contract-universal-signature-forgery.pdf", "Signature1", PdfChangeVerdict.NotAnalyzed, null, null },
        { "pyhanko-contract-signature-in-object-stream.pdf", "Signature1", PdfChangeVerdict.Intact, null, null },
    };

    [Theory]
    [MemberData(nameof(CraftedChanges))]
    public void Shadow_attacks_and_forbidden_changes_are_reported(
        string name, string field, PdfChangeVerdict verdict, PdfChangeClass? deciding, PdfSignaturePermissionKind? broken)
    {
        var file = "documents/signed/" + name;
        var entry = Corpus.Get(file);
        using var document = new PdfReader().Open(Corpus.PathOf(file));
        var token = TestContext.Current.CancellationToken;
        var signature = document.GetSignatures(cancellationToken: token).Single(candidate => candidate.FieldName == field);
        var expected = entry.Expect.Signatures!.Single(candidate => candidate.Field == field);

        var changes = document.ClassifyChanges(signature, cancellationToken: token);

        changes.Verdict.Should().Be(verdict, $"{name}: {Describe(changes)}");

        // The change rules report what the classification says, and nothing for an allowed change a class explains: the
        // manifest's findings, which the validation produces exactly (CorpusValidationTests).
        entry.Expect.Findings.Contains(PdfValidationRuleIds.SignatureForbiddenChange).Should().Be(verdict == PdfChangeVerdict.ForbiddenChanges, name);
        entry.Expect.Findings.Contains(PdfValidationRuleIds.SignatureUnexplainedChange)
            .Should().Be(changes.Changes.Any(change => change.Class == PdfChangeClass.Other && change.BrokenPermission == null), name);

        if (verdict == PdfChangeVerdict.NotAnalyzed)
        {
            // The wrapped and forged signatures close no revision (#720): the forgery's range of zeros is a placeholder; a gap
            // holding more than the /Contents is malformed.
            changes.NotAnalyzedReason.Should().Be(PdfNotAnalyzedReason.NoRevisionClosed, name);
            signature.Revision.Should().BeNull(name);
            signature.Coverage.Should().Be(
                name.Contains("forgery", StringComparison.Ordinal) ? PdfSignatureCoverage.Placeholder : PdfSignatureCoverage.Malformed, name);
            changes.Changes.Should().BeEmpty(name);
            return;
        }

        if (deciding is { } changeClass)
        {
            changes.Changes.Should().Contain(change => change.Class == changeClass && change.BrokenPermission == broken, $"{name}: {Describe(changes)}");
        }

        // A forbidden change of ours is one pyHanko cannot explain, or one past what the certification allows.
        if (verdict == PdfChangeVerdict.ForbiddenChanges)
        {
            (expected.ModificationLevel == "SUSPICIOUS" || expected.ExpectedModificationLevel is "ANNOTATIONS" or "OTHER")
                .Should().BeTrue($"{name}: pyHanko gives {expected.ModificationLevel}");
        }
        else
        {
            changes.Changes.Should().OnlyContain(change => change.BrokenPermission == null, name);
        }
    }

    [Fact]
    public void A_locked_field_changed_beside_an_unlocked_one_breaks_the_lock_alone()
    {
        const string File = "documents/signed/pyhanko-contract-locked-field-changed.pdf";
        using var document = new PdfReader().Open(Corpus.PathOf(File));
        var signature = document.GetSignatures(cancellationToken: TestContext.Current.CancellationToken).Single();

        var changes = document.ClassifyChanges(signature, cancellationToken: TestContext.Current.CancellationToken);

        var fills = changes.Changes.Where(change => change.Class == PdfChangeClass.FormFill).ToList();
        fills.Should().Contain(change => change.BrokenPermission == PdfSignaturePermissionKind.FieldLock && change.FieldName == "Client");
        fills.Should().Contain(change => change.BrokenPermission == null && change.FieldName != "Client");
    }

    [Theory]
    [InlineData("renamed")]
    [InlineData("removed")]
    public void A_locked_field_renamed_or_taken_out_of_the_form_after_signing_is_refused_for_the_lock(string edit)
    {
        // The signed revision of the fixture locks Client: an update that renames it, or takes it out of /Fields, is the
        // lock's, as a fill of it is (#759).
        const string File = "documents/signed/pyhanko-contract-locked-field-changed.pdf";
        var token = TestContext.Current.CancellationToken;
        var bytes = System.IO.File.ReadAllBytes(Corpus.PathOf(File));
        long end;

        using (var full = new PdfReader().Open(bytes))
        {
            var closed = full.GetSignatures(cancellationToken: token).Single().Revision!.Value;
            end = full.GetRevisions(cancellationToken: token).Revisions[closed].End!.Value;
        }

        using var document = new PdfReader().Open(bytes.AsSpan(0, (int)end).ToArray());
        var acroForm = PdfName.Get("AcroForm");
        var fieldsKey = PdfName.Get("Fields");
        var catalog = document.Catalog!;
        var form = (PdfDictionary)catalog.Get(acroForm)!;
        var fields = (PdfArray)form.Get(fieldsKey)!;
        var client = fields.OfType<PdfReference>().Single(item => document.GetObject(item.Id.Number) is PdfDictionary field && field.GetText(PdfName.Get("T")) == "Client");

        if (edit == "renamed")
        {
            var renamed = ((PdfDictionary)document.GetObject(client.Id.Number)).Clone();
            renamed.Set(PdfName.Get("T"), new PdfString("Client2"u8.ToArray()));
            document.SetObject(client.Id, renamed);
        }
        else
        {
            var kept = form.Clone();
            kept.Set(fieldsKey, new PdfArray(fields.Where(item => !ReferenceEquals(item, client))));

            if (catalog.GetRaw(acroForm) is PdfReference holder)
            {
                document.SetObject(holder.Id, kept);
            }
            else
            {
                var edited = catalog.Clone();
                edited.Set(acroForm, kept);
                document.SetObject(((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Id, edited);
            }
        }

        FluentActions.Invoking(() => document.Save(new MemoryStream(), new PdfSaveOptions { Mode = PdfSaveMode.Incremental }))
            .Should().Throw<PdfSignatureInvalidationException>().Which.Permission.Should().Be(PdfSignaturePermissionKind.FieldLock);
    }

    [Fact]
    public void A_field_whose_appearance_lies_over_signed_text_is_a_fill_of_the_named_field()
    {
        const string File = "documents/signed/pyhanko-contract-shadow-replace-field.pdf";
        using var document = new PdfReader().Open(Corpus.PathOf(File));
        var signature = document.GetSignatures(cancellationToken: TestContext.Current.CancellationToken).Single(candidate => candidate.FieldName == "Certification");

        var changes = document.ClassifyChanges(signature, cancellationToken: TestContext.Current.CancellationToken);

        changes.Changes.Where(change => change.Class != PdfChangeClass.Unchanged && change.Class != PdfChangeClass.Metadata)
            .Should().OnlyContain(change => change.Class == PdfChangeClass.FormFill && change.FieldName != null);
    }

    [Theory]
    [InlineData("vendor/node-signpdf/pdfkit-node-signpdf-unsigned-placeholder.pdf")]
    [InlineData("vendor/us-federal/livecycle-irs-1040-2022-xfa-ur3.pdf")]
    [InlineData("vendor/fr-licence-ouverte/livecycle-es9-cerfa-14880-xfa-form.pdf")]
    [InlineData("vendor/uk-ogl/indesign-acrobat-hmcts-n208-form.pdf")]
    public void Placeholders_and_usage_rights_are_described_not_trusted(string file)
    {
        // node-signpdf's placeholder was never signed: it covers nothing and closes no revision. A usage-rights signature,
        // which neither pyHanko nor pdfsig reads, is listed with the coverage the file's own %%EOF positions give and the
        // rights it grants, kept as written: described, never weighed.
        var entry = Corpus.Get(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));
        var token = TestContext.Current.CancellationToken;
        var expected = entry.Expect.Signatures!.Should().ContainSingle().Subject;

        var signature = document.GetSignatures(cancellationToken: token).Should().ContainSingle().Subject;

        if (expected.PermsKey is null)
        {
            signature.Coverage.Should().Be(PdfSignatureCoverage.Placeholder, entry.Name);
            signature.Revision.Should().BeNull(entry.Name);
            var changes = document.ClassifyChanges(signature, cancellationToken: token);
            changes.Verdict.Should().Be(PdfChangeVerdict.NotAnalyzed, entry.Name);
            changes.NotAnalyzedReason.Should().Be(PdfNotAnalyzedReason.NoRevisionClosed, entry.Name);
            return;
        }

        expected.Referee.Should().Be("eof-positions", entry.Name);
        signature.Kind.Should().Be(PdfSignatureKind.UsageRights, entry.Name);
        signature.FieldName.Should().BeNull(entry.Name);
        signature.Coverage.Should().Be(Coverage(expected.Coverage!), entry.Name);
        signature.Revision.Should().Be(expected.ExpectedRevision, entry.Name);
        signature.Permissions.UsageRights.Should().NotBeNull(entry.Name);
        signature.Permissions.DocMdp.Should().BeNull(entry.Name);
    }

    public static TheoryData<string> DamagedRemoteSignatures =>
    [
        "remote/eu-dss/dss-signed-widget-self-parent-startxref-past-eof.pdf",
        "remote/pdfium-tests/foxit-phantompdf-certification-signature-garbage-bbox.pdf",
        "remote/pdfium-tests/foxit-phantompdf-certification-signature-visible.pdf",
        "remote/pdfium-tests/foxit-phantompdf-approval-signature-rsa1024.pdf",
    ];

    [Theory]
    [MemberData(nameof(DamagedRemoteSignatures))]
    public void Malformed_signatures_are_reported_never_trusted(string file)
    {
        // EU DSS's DSS-1872 file: a startxref and a byte range past the file's end, a /Contents shorter than its gap, a widget
        // that is its own parent — pyHanko cannot read it; the range is malformed, the cycle walked once, nothing thrown.
        // Foxit's certification over a garbage /BBox — damage inside the signed range — and its single-save signatures cover
        // the whole file, as pyHanko says. Remote, on the nightly job (ADR 32).
        Assert.SkipUnless(Corpus.Paths.Contains(file), $"{file} is a remote document this machine did not fetch");
        var entry = Corpus.Get(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
        var token = TestContext.Current.CancellationToken;

        var signatures = document.GetSignatures(cancellationToken: token);

        signatures.Should().NotBeEmpty(entry.Name);
        signatures.Select(signature => signature.FieldName).Should().OnlyHaveUniqueItems(entry.Name);

        if (entry.Expect.Signatures is not { } expected)
        {
            signatures.Should().OnlyContain(signature => signature.Coverage == PdfSignatureCoverage.Malformed, entry.Name);
            signatures.Should().OnlyContain(signature => document.ClassifyChanges(signature, null, token).Verdict == PdfChangeVerdict.NotAnalyzed, entry.Name);
            return;
        }

        signatures.Should().HaveCount(expected.Length, entry.Name);

        foreach (var signature in expected)
        {
            var ours = signatures.Single(candidate => candidate.FieldName == signature.Field);
            ours.Coverage.Should().Be(PdfSignatureCoverage.WholeFile, entry.Name);
            ours.Coverage.Should().Be(Coverage(signature.Coverage!), entry.Name);
            document.ClassifyChanges(ours, cancellationToken: token).Verdict.Should().Be(PdfChangeVerdict.Intact, entry.Name);
        }
    }

    public static TheoryData<string> EncryptedSignedDocuments =>
        [.. Corpus.PathsWhere(document => document.Expect.Signatures is { Length: > 0 } && document.Expect.Encrypted)];

    [Theory]
    [MemberData(nameof(EncryptedSignedDocuments))]
    public void Encrypted_documents_get_coverage_without_decryption(string file)
    {
        var entry = Corpus.Get(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));
        var token = TestContext.Current.CancellationToken;

        foreach (var signature in document.GetSignatures(cancellationToken: token))
        {
            var changes = document.ClassifyChanges(signature, cancellationToken: token);

            signature.Coverage.Should().NotBe(PdfSignatureCoverage.Undecidable, entry.Name);
            changes.Verdict.Should().Be(PdfChangeVerdict.NotAnalyzed, entry.Name);
            changes.NotAnalyzedReason.Should().Be(PdfNotAnalyzedReason.Encrypted, entry.Name);
        }
    }

    internal static string Describe(PdfSignatureChanges changes) => ModificationLevels.Describe(changes);

    private static PdfSignatureKind Kind(string kind) => kind switch
    {
        "approval" => PdfSignatureKind.Approval,
        "certification" => PdfSignatureKind.Certification,
        "document-timestamp" => PdfSignatureKind.DocumentTimestamp,
        "usage-rights" => PdfSignatureKind.UsageRights,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "a kind the manifest's schema does not define"),
    };

    private static PdfSignatureCoverage Coverage(string coverage) => coverage switch
    {
        "ENTIRE_FILE" => PdfSignatureCoverage.WholeFile,
        "ENTIRE_REVISION" => PdfSignatureCoverage.WholeRevision,
        "CONTIGUOUS_BLOCK_FROM_START" => PdfSignatureCoverage.Partial,
        "UNCLEAR" => PdfSignatureCoverage.Malformed,
        _ => throw new ArgumentOutOfRangeException(nameof(coverage), coverage, "a coverage pyHanko does not give"),
    };

    /// <summary>The GPO's certification of the United States Code, DocMDP 1: no change but a security store or a time stamp.</summary>
    private const string GpoCertification = "vendor/us-federal/itext-govinfo-us-code-certified.pdf";

    [Theory]
    [MemberData(nameof(SignedDocuments))]
    public void The_guard_finds_what_the_classification_of_the_file_written_adds(string file)
    {
        // An /Info edit of each signed document: each (signature, object, permission) the guard holds against the update is
        // one the classification of the file written finds that the classification of the file read did not.
        var token = TestContext.Current.CancellationToken;
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.Encrypted, $"{entry.Name}: an encrypted document is refused for its encryption, not judged");
        var options = CorpusReadingTests.OptionsFor(entry);
        using var document = new PdfReader(options).Open(Corpus.PathOf(file), cancellationToken: token);

        var info = document.Info?.Clone() ?? new PdfDictionary();
        info.Set(PdfName.Get("Producer"), new PdfString("Edited"u8.ToArray()));
        document.SetInfo(info);
        var monitor = new IO.OperationMonitor(null, token);
        var held = new HashSet<string>(StringComparer.Ordinal);

        foreach (var broken in document.WouldBreakSignatures(null, ref monitor))
        {
            var at = IndexOf(document.GetSignatures(), broken.Signature);

            foreach (var change in broken.Changes)
            {
                held.Add($"{at} {change.Id} {change.BrokenPermission}");
            }
        }

        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: token);
        using var written = new PdfReader(options).Open(output.ToArray(), cancellationToken: token);
        var read = document.GetSignatures();
        var listed = written.GetSignatures();
        var added = new HashSet<string>(StringComparer.Ordinal);

        for (var at = 0; at < read.Count; at++)
        {
            var before = Pairs(document.ClassifyChanges(read[at]));

            foreach (var pair in Pairs(written.ClassifyChanges(listed[at])))
            {
                if (!before.Contains(pair))
                {
                    added.Add($"{at} {pair}");
                }
            }
        }

        held.Should().BeEquivalentTo(added);

        static HashSet<string> Pairs(PdfSignatureChanges changes)
        {
            var pairs = new HashSet<string>(StringComparer.Ordinal);

            foreach (var change in changes.Changes)
            {
                if (change.BrokenPermission is { } permission)
                {
                    pairs.Add($"{change.Id} {permission}");
                }
            }

            return pairs;
        }

        static int IndexOf(IReadOnlyList<PdfSignatureInfo> signatures, PdfSignatureInfo signature)
        {
            for (var at = 0; at < signatures.Count; at++)
            {
                if (ReferenceEquals(signatures[at], signature) || signatures[at].Id == signature.Id)
                {
                    return at;
                }
            }

            return -1;
        }
    }

    [Fact]
    public void A_save_that_would_void_a_certification_is_refused()
    {
        // M04 slice 9's proof: an /Info edit of the certified file is refused, naming the certification and its permission, and
        // written when the caller insists, the loss reported; a security store added is written; an empty change set never
        // refused. The integration suite holds a page changed, refused and insisted on, to pyHanko, which calls it suspicious;
        // the /Info edit alone pyHanko allows, the disagreement the Metadata class records.
        var token = TestContext.Current.CancellationToken;
        var update = new PdfSaveOptions { Mode = PdfSaveMode.Incremental };

        using (var document = new PdfReader().Open(Corpus.PathOf(GpoCertification), cancellationToken: token))
        {
            var info = document.Info!.Clone();
            info.Set(PdfName.Get("Producer"), new PdfString("Edited"u8.ToArray()));
            document.SetInfo(info);

            var refusal = FluentActions.Invoking(() => document.Save(new MemoryStream(), update, cancellationToken: token))
                .Should().Throw<PdfSignatureInvalidationException>().Which;
            refusal.FieldName.Should().Be("USGPOSignature");
            refusal.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);

            var insisted = document.Save(new MemoryStream(), update with { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: token);
            insisted.Diagnostics.Should().ContainSingle(report => report.Code == Diagnostics.PdfDiagnosticCode.WriteSignatureInvalidated);
        }

        using (var document = new PdfReader().Open(Corpus.PathOf(GpoCertification), cancellationToken: token))
        {
            // The same edit with the version raised to 2.0: the catalog's /Version is a security store's class, which a lone
            // metadata change does not hide behind (#758).
            var info = document.Info!.Clone();
            info.Set(PdfName.Get("Producer"), new PdfString("Edited"u8.ToArray()));
            document.SetInfo(info);

            FluentActions.Invoking(() => document.Save(new MemoryStream(), update with { Version = PdfOutputVersion.Pdf20 }, cancellationToken: token))
                .Should().Throw<PdfSignatureInvalidationException>().Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
        }

        using (var document = new PdfReader().Open(Corpus.PathOf(GpoCertification), cancellationToken: token))
        {
            // An object nothing refers to, saved under 2.0: the metadata the save's plan writes is a lone metadata change.
            document.AddObject(new PdfDictionary());

            FluentActions.Invoking(() => document.Save(new MemoryStream(), update with { Version = PdfOutputVersion.Pdf20 }, cancellationToken: token))
                .Should().Throw<PdfSignatureInvalidationException>().Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
        }

        using (var document = new PdfReader().Open(Corpus.PathOf(GpoCertification), cancellationToken: token))
        {
            // No edit at all, saved under 2.0: the update still writes the metadata and the catalog, and is judged (#758).
            FluentActions.Invoking(() => document.Save(new MemoryStream(), update with { Version = PdfOutputVersion.Pdf20 }, cancellationToken: token))
                .Should().Throw<PdfSignatureInvalidationException>().Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
        }

        using (var document = new PdfReader().Open(Corpus.PathOf(GpoCertification), cancellationToken: token))
        {
            var catalogId = ((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Id;
            var catalog = document.Catalog!.Clone();
            var store = new PdfDictionary();
            store.Set(PdfName.Get("Certs"), new PdfArray());
            catalog.Set(PdfName.Get("DSS"), document.AddObject(store));
            document.SetObject(catalogId, catalog);

            document.Save(new MemoryStream(), update, cancellationToken: token).Diagnostics
                .Should().NotContain(report => report.Code == Diagnostics.PdfDiagnosticCode.WriteSignatureInvalidated, "a security store is what DocMDP 1 allows");
        }

        using (var document = new PdfReader().Open(Corpus.PathOf(GpoCertification), cancellationToken: token))
        {
            document.Save(new MemoryStream(), update, cancellationToken: token).ObjectsWritten.Should().Be(0, "an empty change set is never refused");
        }
    }
}
