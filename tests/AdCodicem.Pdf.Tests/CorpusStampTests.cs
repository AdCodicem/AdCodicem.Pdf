using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Every committed document, a text mark put on every page (M09): what a save adds to it, beside what it leaves as it was.
/// </summary>
public sealed class CorpusStampTests
{
    private const string Said = "MARKED 42";

    private static readonly PdfStamp Mark = PdfStamp.CreateBuilder().Line(Said).Build();
    private static readonly PdfStamper Stamper = new(options => options.RemoveBrokenClaims());
    private static readonly PdfSaveOptions Update = new() { Mode = PdfSaveMode.Incremental };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Documents => [.. Corpus.PathsWhere(document => !document.Expect.Encrypted)];

    public static TheoryData<string> RewritableDocuments =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.CatalogRecoverable)];

    public static TheoryData<string> EncryptedDocuments => [.. Corpus.PathsWhere(document => document.Expect.Encrypted)];

    [Theory]
    [MemberData(nameof(Documents))]
    public void Stamping_changes_only_the_stamped_pages(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Stamping_changes_only_the_stamped_pages)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var input = Corpus.Read(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(input);
        var pages = Stamp(document, entry);
        var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        var bytes = output.ToArray();
        bytes.AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue($"{entry.Name} is a byte-identical prefix of its update");

        if (pages.Count == 0)
        {
            bytes.Length.Should().Be(input.Length);
            return;
        }

        using var stamped = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(bytes);
        var expected = pages.Select(id => id.Number).ToHashSet();

        if (result.Diagnostics.Contains(PdfDiagnosticCode.WriteVersionRaised))
        {
            // The catalog, which declares the version the file already needed.
            _ = expected.Add(((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Id.Number);
        }

        if (result.Report.Contains(PdfOperationCode.StampConformanceClaimRemoved))
        {
            // Some documents claim PDF/A without the output intent any color of the device's asks for: the claim goes with the mark,
            // and the metadata with it where it does not parse, which the catalog then no longer names.
            _ = expected.Add(MetadataHolder(document));
        }

        if (CorpusRoundTripTests.RewritesMetadata(result))
        {
            // PDF 2.0 keeps what /Info said in XMP, and the two forms are kept in step: in the packet, or in one the catalog names.
            _ = expected.Add(MetadataHolder(document));
        }

        if (document.WasRepaired)
        {
            // The streams whose length the reader corrected (#1363).
            expected.UnionWith(UpdateStreamLengthTests.WronglyDeclared(document));
        }

        // Offsets count from the header.
        var header = input.AsSpan().IndexOf("%PDF-"u8);

        // The objects the document had that the revision writes, by where the index of the file written finds them.
        stamped.Reader.Index
            .Where(row => row.Value.Kind == IO.XRef.XRefEntryKind.Regular && row.Value.Offset >= input.Length - Math.Max(header, 0) && document.Reader.Index.TryGet(row.Key, out _))
            .Select(row => row.Key).Order().Should().Equal(expected.Order(), $"the update of {entry.Name} redefines the pages marked and nothing else");

        var revisions = stamped.GetRevisions(cancellationToken: TestContext.Current.CancellationToken).Revisions;

        // A document whose index was rebuilt has no revision to compare with, nor one whose end is damaged, so that where it stops is not known.
        if (!document.WasRepaired && revisions[^2].End is not null)
        {
            var difference = stamped.GetRevisions(cancellationToken: TestContext.Current.CancellationToken).Compare(revisions[^2], revisions[^1], cancellationToken: TestContext.Current.CancellationToken);
            difference.Changed.Select(id => id.Number).Order().Should().Equal(expected.Order(), $"M04's comparison of {entry.Name} finds the same");
            difference.Freed.Should().BeEmpty();
        }

        stamped.Pages.Count.Should().Be(document.Pages.Count);
    }

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public void A_rewritten_stamped_document_keeps_every_other_object(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(A_rewritten_stamped_document_keeps_every_other_object)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var original = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
        var marked = new Dictionary<PdfObjectId, PdfObject?>();

        foreach (var id in Stamp(original, entry))
        {
            marked[id] = original.Pages.First(page => page.Id == id).Values.Resources;
        }

        var output = new MemoryStream();
        var result = original.Save(output, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        using var stamped = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output.ToArray());
        stamped.WasRepaired.Should().BeFalse();
        PdfGraphComparer.Compare(
            original,
            stamped,
            result.Diagnostics.Contains(PdfDiagnosticCode.WriteCatalogVersionDropped),
            CorpusRoundTripTests.RewritesMetadata(result),
            marked).Should().BeNull($"{entry.Name} marked holds everything it held");
    }

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public void Stamping_again_updates_rather_than_stacks(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Stamping_again_updates_rather_than_stacks)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var options = CorpusReadingTests.OptionsFor(entry);
        using var original = new PdfReader(options).Open(Corpus.PathOf(file));
        var marked = Stamp(original, entry);
        var once = Rewritten(original);

        using var first = new PdfReader(options).Open(once);
        Stamper.Find(first).Sum(mark => mark.Pages.Count).Should().Be(marked.Count, $"every page marked of {entry.Name} says so");
        _ = Stamp(first, entry);
        Rewritten(first).AsSpan().SequenceEqual(once).Should().BeTrue($"{entry.Name} stamped twice is {entry.Name} stamped once");
    }

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public void Removing_our_marks_leaves_everyone_elses(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Removing_our_marks_leaves_everyone_elses)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var options = CorpusReadingTests.OptionsFor(entry);
        using var original = new PdfReader(options).Open(Corpus.PathOf(file));
        Stamper.Find(original).Should().BeEmpty("what other programs draw is no mark of ours");
        Stamper.Remove(original, Mark.Id).Should().Be(0);
        var before = Rewritten(original);
        var marked = Stamp(original, entry);
        using var stamped = new PdfReader(options).Open(Rewritten(original));

        if (original.PendingReport.Entries.Any(reported => reported.Code == PdfOperationCode.StampConformanceClaimRemoved))
        {
            // A claim the mark broke does not come back with it: the document is the one it was, without the claim.
            Stamper.Remove(original, Mark.Id).Should().Be(marked.Count);
            before = Rewritten(original);
        }

        using var plain = new PdfReader(options).Open(before);

        Stamper.Remove(stamped, Mark.Id).Should().Be(marked.Count);
        using var removed = new PdfReader(options).Open(Rewritten(stamped));

        Stamper.Find(removed).Should().BeEmpty();
        PdfGraphComparer.Compare(plain, removed).Should().BeNull($"{entry.Name} is what it was before it was marked");
    }

    private static byte[] Rewritten(PdfDocument document)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        return output.ToArray();
    }

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public void Extraction_finds_the_page_and_the_stamp_and_nothing_else(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Extraction_finds_the_page_and_the_stamp_and_nothing_else)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var original = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
        var marked = Stamp(original, entry).ToHashSet();
        var output = new MemoryStream();
        _ = original.Save(output, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        using var stamped = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output.ToArray());

        for (var i = 0; i < original.Pages.Count; i++)
        {
            var before = original.Pages[(PdfPageIndex)i];

            if (before.Id is not { } id || !marked.Contains(id))
            {
                continue;
            }

            var page = StampedPage.Of(stamped, i);
            var shown = ShownText.Of(MarkOf(page), page.Resources);
            shown.Select(line => line.Text).Should().Equal([Said], $"page {i} of {entry.Name} says what the mark does after its content");

            // As the page's reader sees it: level, from left to right, in the middle.
            var seen = ContentMatrix.OfPage(before);
            var area = seen.Apply(before.CropBox);
            var (start, end) = (seen.Apply(shown[0].X, shown[0].Y), seen.Apply(shown[0].End, shown[0].EndY));
            end.Y.Should().BeApproximately(start.Y, 0.01);
            end.X.Should().BeGreaterThan(start.X);
            ((start.X + end.X) / 2).Should().BeApproximately(area.Width / 2, 0.01);
            start.Y.Should().BeInRange(area.Height * 0.4, area.Height / 2);
        }
    }

    /// <summary>The rotated, landscape, offset and user-unit pages of the corpus, and a scan of pages of two sizes.</summary>
    [Theory]
    [InlineData("vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf")]
    [InlineData("vendor/opf-format-corpus/distiller7-pscript5-census-housing-units-2005.pdf")]
    [InlineData("vendor/opf-format-corpus/distiller952-pscript5-kb-pdf-risk-inventory.pdf")]
    [InlineData("vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf")]
    [InlineData("vendor/us-federal/print-to-pdf-excel-dod-fcf-rates-2021.pdf")]
    [InlineData("vendor/opf-format-corpus/ibooks-author11-quartz-lorem-ipsum.pdf")]
    [InlineData("vendor/us-federal/xerox-workcentre-5755-ocr-hud-fonsi-mrc.pdf")]
    [InlineData("vendor/pdf-association/handwritten-compacted-syntax.pdf")]
    [InlineData("vendor/us-federal/acrobat3-import-irs-1040-1988-scan.pdf")]
    public void A_stamp_lands_where_the_reader_sees_it(string file)
    {
        // Ten millimeters from both edges.
        const double Margin = 72 / 2.54;
        var entry = Corpus.Get(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line(Said).AtTopRight(Margin, Margin).Build());
        var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
        using var stamped = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output.ToArray());

        for (var i = 0; i < document.Pages.Count; i++)
        {
            var shown = StampedPage.Of(stamped, i);
            var line = ShownText.Of(MarkOf(shown), shown.Resources).Should().ContainSingle().Subject;

            // By the specification alone: /Rotate turns the page clockwise, and its unit is /UserUnit times 1/72 inch.
            var page = document.Pages[(PdfPageIndex)i];
            var box = page.CropBox;
            var (above, right) = page.Rotate.Value switch
            {
                90 => (line.End - box.Left, box.Top - line.EndY),
                180 => (line.EndY - box.Bottom, line.End - box.Left),
                270 => (box.Right - line.End, line.EndY - box.Bottom),
                _ => (box.Top - line.EndY, box.Right - line.End),
            };
            (right * page.UserUnit).Should().BeApproximately(Margin, 0.01, $"page {i} of {file}, turned by {page.Rotate}");

            // The baseline of a line of 12 points, in the 14.4 it takes.
            (above * page.UserUnit).Should().BeInRange(Margin + 7.2, Margin + 14.4, $"page {i} of {file}, turned by {page.Rotate}");
        }
    }

    [Theory]
    [InlineData("documents/invoice/chromium-invoice-fr.pdf", "")]
    [InlineData("documents/report/chromium-report-fr.pdf", "")]
    [InlineData("vendor/node-signpdf/pdfkit-node-signpdf-unsigned-placeholder.pdf", "stamp.content-balanced")]
    [InlineData("vendor/pdf-association/handwritten-inline-image-abbreviations.pdf", "stamp.content-balanced")]
    [InlineData("vendor/opf-format-corpus/distiller4-congress-hr1904-enrolled-bill.pdf", "stamp.placed-under")]
    [InlineData("vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf", "stamp.placed-under")]
    [InlineData("vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", "stamp.placed-under stamp.content-closed")]
    [InlineData("vendor/us-federal/distiller3-mac-msha-crusher-dust-card-1997.pdf", "")]
    public void A_stamp_survives_whatever_the_page_leaves_behind(string file, string code)
    {
        var entry = Corpus.Get(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
        _ = Stamp(document, entry);
        var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        string.Join(' ', result.Report.Entries.Select(reported => reported.Code.Value).Distinct()).Should().Be(code);
        using var stamped = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output.ToArray());

        for (var i = 0; i < stamped.Pages.Count; i++)
        {
            // Read as a viewer does, from the first operator to the last: the mark is drawn at the depth the page starts with.
            var diagnostics = new PdfDiagnostics();
            var page = StampedPage.Of(stamped, i);
            var contents = stamped.Pages[(PdfPageIndex)i].Dictionary.Get(PdfName.Contents)!;
            var whole = PdfContentBalance.Of(PdfContentSequence.Join(contents, stamped.Reader.Guard, stamped.Reader, diagnostics), diagnostics);
            whole.Should().Be(default(PdfContentBalance) with { UnansweredMarkEnds = whole.UnansweredMarkEnds, HoldsBox = whole.HoldsBox }, $"page {i} of {entry.Name} leaves nothing open");
            MarkOf(page);
        }
    }

    /// <summary>The documents whose PDF/A claim veraPDF upholds or rejects, which the library reads: each claims one all the same.</summary>
    public static TheoryData<string> ClaimingDocuments =>
        [.. Corpus.PathsWhere(document => document.Expect.ClaimsConformance is not null && document.Expect.ConformanceValid is not null && !document.Expect.Encrypted)];

    [Theory]
    [MemberData(nameof(ClaimingDocuments))]
    public void A_mark_never_breaks_a_claim_in_silence(string file)
    {
        var entry = Corpus.Get(file);
        var standard = Mark with { Style = Mark.Style with { Font = PdfTextFont.Standard(PdfStandardFont.Helvetica) } };
        var faded = Mark with { Opacity = PdfOpacity.Create(0.5) };
        var red = Mark with { Style = Mark.Style with { Color = new PdfRgbColor(1, 0, 0) } };
        var isFirst = entry.Expect.ClaimsConformance!.StartsWith("PDF/A-1", StringComparison.Ordinal);
        var broken = new List<PdfStamp> { standard };

        using (var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file)))
        {
            var intent = document.Claims.Read().IntentComponents;

            // A valid PDF/A document may do without one, where all its colors are device independent.
            intent.Should().Be(document.Catalog!.Get(PdfName.OutputIntents) is not PdfArray { Count: > 0 } ? 0 : file.Contains("distiller10-eu", StringComparison.Ordinal) ? 4 : 3);

            if (isFirst || intent == 0)
            {
                broken.Add(faded);
            }

            if (intent != 3)
            {
                broken.Add(red);
            }

            if (intent == 0)
            {
                // The default gray is the device's too.
                broken.Add(Mark);
            }
        }

        foreach (var stamp in broken)
        {
            using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
            var claimed = document.Claims.Read().Claims;
            FluentActions.Invoking(() => new PdfStamper().Stamp(document, stamp)).Should().Throw<PdfConformanceException>().WithMessage($"*{claimed.PdfA}*ISO 19005-{claimed.PdfAPart}, 6.*");
            Stamper.Stamp(document, stamp);
            var output = new MemoryStream();
            var result = document.Save(output, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
            using var saved = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output.ToArray());

            // A PDF/UA claim falls with a font no file embeds alone.
            saved.Claims.Read().Claims.Should().Be(new ConformanceClaims(PdfUAPart: ReferenceEquals(stamp, standard) ? 0 : claimed.PdfUAPart));
            result.Report.Count(PdfOperationCode.StampConformanceClaimRemoved).Should().Be(ReferenceEquals(stamp, standard) && claimed.PdfUAPart > 0 ? 2 : 1);
        }

        foreach (var stamp in (PdfStamp[])[Mark, faded, red])
        {
            using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));

            if (!broken.Contains(stamp) && document.Claims.Read().IntentComponents > 0)
            {
                FluentActions.Invoking(() => new PdfStamper().Stamp(document, stamp)).Should().NotThrow();
            }
        }
    }

    [Theory]
    [MemberData(nameof(EncryptedDocuments))]
    public void Encrypted_documents_are_refused_until_m16(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Encrypted_documents_are_refused_until_m16)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));
        FluentActions.Invoking(() => Stamper.Stamp(document, Mark)).Should().Throw<PdfEncryptedException>();
        FluentActions.Invoking(() => Stamper.Remove(document, Mark.Id)).Should().Throw<PdfEncryptedException>();
    }

    public static TheoryData<string> CertifiedDocuments => Signed(static kinds => kinds.Contains("certification"));

    public static TheoryData<string> ApprovedDocuments => Signed(static kinds => !kinds.Contains("certification") && kinds.Any(kind => kind != "usage-rights"));

    [Theory]
    [MemberData(nameof(CertifiedDocuments))]
    public void Certified_documents_are_refused_unless_the_caller_insists(string file)
    {
        var entry = Corpus.Get(file);
        var input = Corpus.Read(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(input);
        Stamper.Stamp(document, Mark);
        var certification = document.GetSignatures(cancellationToken: Token).First(signature => signature.Kind == PdfSignatureKind.Certification);
        using var output = new MemoryStream();

        var refusal = FluentActions.Invoking(() => document.Save(output, Update)).Should().Throw<PdfSignatureInvalidationException>(entry.Name).Which;
        refusal.FieldName.Should().Be(certification.FieldName);
        refusal.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
        output.Length.Should().Be(0);

        var result = document.Save(output, Update with { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        output.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue($"{entry.Name} is a byte-identical prefix of its update");
        result.Diagnostics.Contains(PdfDiagnosticCode.WriteSignatureInvalidated).Should().BeTrue(entry.Name);
        using var stamped = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output.ToArray());
        var after = stamped.GetSignatures(cancellationToken: Token).First(signature => signature.Kind == PdfSignatureKind.Certification);
        after.ByteRange.Should().Equal(certification.ByteRange);
        stamped.ClassifyChanges(after, cancellationToken: Token).Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges, entry.Name);
    }

    /// <summary>DocuSign's seal locks every field, and the page it is on is shown turned: writing it upright moves the seal's own field.</summary>
    [Fact]
    public void A_page_whose_signature_locks_its_fields_is_straightened_only_where_the_caller_insists()
    {
        var input = Corpus.Read("vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf");
        using var document = new PdfReader().Open(input);
        document.Pages.FlattenRotation();
        using var output = new MemoryStream();

        var refusal = FluentActions.Invoking(() => document.Save(output, Update)).Should().Throw<PdfSignatureInvalidationException>().Which;
        refusal.Permission.Should().Be(PdfSignaturePermissionKind.FieldLock);
        refusal.FieldName.Should().Be(document.GetSignatures(cancellationToken: Token).Should().ContainSingle().Subject.FieldName);
        output.Length.Should().Be(0);

        var result = document.Save(output, Update with { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        output.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue("the revision signed is a byte-identical prefix of the update");
        result.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteSignatureInvalidated).Should().ContainSingle();
    }

    [Theory]
    [MemberData(nameof(ApprovedDocuments))]
    public void Signed_documents_are_stamped_after_their_signatures(string file)
    {
        var entry = Corpus.Get(file);
        var input = Corpus.Read(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(input);
        var before = document.GetSignatures(cancellationToken: Token);
        var signed = before.Where(signature => signature.ByteRange.Count >= 4).ToList();
        Stamper.Stamp(document, Mark);
        using var output = new MemoryStream();

        if (signed.Count > 0)
        {
            FluentActions.Invoking(() => document.Save(output, PdfSaveOptions.Default)).Should().Throw<PdfSignatureInvalidationException>(entry.Name);
            FluentActions.Invoking(() => document.Save(output, Update with { Signatures = PdfSignaturePolicy.RefuseSignedDocuments }))
                .Should().Throw<PdfSignatureInvalidationException>(entry.Name);
            output.Length.Should().Be(0);
        }

        var result = document.Save(output, Update);
        output.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue($"{entry.Name} is a byte-identical prefix of its update");
        result.Report.Entries.Count(report => report.Code == PdfOperationCode.ChangedAfterSignature).Should().Be(signed.Count > 0 ? 1 : 0, entry.Name);
        using var stamped = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output.ToArray());
        stamped.GetSignatures(cancellationToken: Token).Select(signature => string.Join(' ', signature.ByteRange))
            .Should().Equal(before.Select(signature => string.Join(' ', signature.ByteRange)), $"no signature of {entry.Name} covers another byte");
    }

    [Theory]
    [InlineData("vendor/uk-ogl/indesign-acrobat-hmcts-n208-form.pdf")]
    [InlineData("vendor/us-federal/livecycle-irs-1040-2022-xfa-ur3.pdf")]
    [InlineData("vendor/fr-licence-ouverte/livecycle-es9-cerfa-14880-xfa-form.pdf")]
    public void Usage_rights_and_dynamic_forms_are_reported(string file)
    {
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.Read(file));
        document.Save(new MemoryStream(), Update).Report.Entries.Should().BeEmpty("an update that changes nothing withdraws nothing");
        Stamper.Stamp(document, Mark);

        var codes = document.Save(new MemoryStream(), Update).Report.Entries.Select(report => report.Code).ToList();

        codes.Should().ContainSingle(code => code == PdfOperationCode.UsageRightsBroken);
        codes.Should().NotContain([PdfOperationCode.ChangedAfterSignature, PdfOperationCode.XfaPlaceholderChanged], "the rights are the only signature, and the form static");
    }

    private static TheoryData<string> Signed(Func<string[], bool> kinds) =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.Signatures is { Length: > 0 } signatures && kinds([.. signatures.Select(signature => signature.Kind)]))];

    /// <summary>
    /// The seventeen pages of the corpus whose content no viewer reads to its end, which a mark over them would not be seen on.
    /// </summary>
    [Theory]
    [InlineData("distiller3-dea-cfr-damaged", 1, 11, 12)]
    [InlineData("distiller4-congress-hr1904-enrolled-bill", 10)]
    [InlineData("distiller405-gpo-house-committee-markup", 21)]
    [InlineData("distiller7-pscript5-census-housing-units-2005", 2)]
    [InlineData("groff-distiller405-mac-usgs-gps-noise-spectra", 16, 17)]
    [InlineData("pdfmaker707-word-law-library-iraq-legal-history", 3, 11, 31)]
    [InlineData("word9-distiller405-usgs-nwql-volatile-organics-methods", 4, 18, 22, 71, 77, 80)]
    public void Marks_are_drawn_under_the_pages_viewers_stop_in(string name, params int[] pages)
    {
        var file = $"vendor/opf-format-corpus/{name}.pdf";
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file));
        Stamper.Stamp(document, Mark);
        var output = new MemoryStream();
        var result = document.Save(output);
        result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.MarkPlacedUnder).Select(entry => entry.PageIndex!.Value.Value).Should().Equal(pages);
        using var stamped = new PdfReader().Open(output.ToArray());

        for (var i = 0; i < stamped.Pages.Count; i++)
        {
            StampedPage.Of(stamped, i).Prefix.Contains("/Artifact", StringComparison.Ordinal).Should().Be(pages.Contains(i), $"page {i} of {name}");
        }
    }

    /// <summary>Gives the content of the one mark of <paramref name="page"/>: before its content where that is damaged, after it otherwise.</summary>
    private static string MarkOf(StampedPage page)
    {
        var drawn = new[] { page.Prefix, page.Suffix }.Where(content => content.Contains("/Artifact", StringComparison.Ordinal)).Should().ContainSingle().Subject;
        return drawn[drawn.IndexOf("/Artifact", StringComparison.Ordinal)..];
    }

    /// <summary>Gives the number of the object that holds the document's metadata, or that a save writes again to name it.</summary>
    private static int MetadataHolder(PdfDocument document) =>
        ((PdfReference)(document.Catalog!.GetRaw(PdfName.Metadata) ?? document.Trailer.GetRaw(PdfName.Root))!).Id.Number;

    /// <summary>Marks every page of the document that is an object of its own, and gives them.</summary>
    private static List<PdfObjectId> Stamp(PdfDocument document, CorpusDocument entry)
    {
        var own = Enumerable.Range(0, document.Pages.Count).Where(page => document.Pages[(PdfPageIndex)page].Id is { } id && document.GetObject(id) is PdfDictionary).ToArray();

        if (own.Length == document.Pages.Count)
        {
            Stamper.Stamp(document, Mark);
        }
        else
        {
            FluentActions.Invoking(() => Stamper.Stamp(document, Mark)).Should().Throw<InvalidOperationException>().WithMessage("*no page object of its own*");

            if (own.Length == 0)
            {
                return [];
            }

            Stamper.Stamp(document, Mark with { Pages = PdfPageSelection.Create([.. own.Select(page => (PdfPageSelectionItem)page)]) });
            TestContext.Current.SendDiagnosticMessage($"{entry.Name}: {document.Pages.Count - own.Length} pages are no object");
        }

        return [.. own.Select(page => document.Pages[(PdfPageIndex)page].Id!.Value)];
    }
}
