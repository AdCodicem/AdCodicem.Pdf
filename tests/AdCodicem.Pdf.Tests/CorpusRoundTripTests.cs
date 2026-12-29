using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Every document not encrypted whose catalog a reader recovers, rewritten in full and read back: sound, the same pages, the
/// same object graph, and the same bytes from one save to the next (M03, slice 3) — with the cross-reference section
/// <see cref="PdfCrossReferenceFormat.Auto"/> chooses and with the other, a stream with object streams or a table without
/// (slice 4).
/// </summary>
public sealed partial class CorpusRoundTripTests
{
    public static TheoryData<string> RewritableDocuments =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.CatalogRecoverable)];

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public void Every_document_survives_a_full_rewrite_with_its_object_graph_intact(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Every_document_survives_a_full_rewrite_with_its_object_graph_intact)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var original = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));

        if (IsSigned(entry))
        {
            FluentActions.Invoking(() => original.Save(new MemoryStream())).Should().Throw<PdfSignatureInvalidationException>($"{entry.Name} is signed and a full rewrite is refused by default");
        }

        AssertRoundTrip(entry, original, new PdfSaveOptions());
    }

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public void Every_document_survives_a_full_rewrite_in_the_format_auto_does_not_choose(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Every_document_survives_a_full_rewrite_in_the_format_auto_does_not_choose)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var original = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));

        AssertRoundTrip(entry, original, Other(original));
    }

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public void Rewriting_is_deterministic_and_a_fixed_point(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Rewriting_is_deterministic_and_a_fixed_point)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var options = CorpusReadingTests.OptionsFor(entry);
        PdfSaveOptions other;

        using (var original = new PdfReader(options).Open(Corpus.Read(file)))
        {
            other = Other(original);
        }

        foreach (var save in (PdfSaveOptions[])[Invalidating, other])
        {
            var first = Rewrite(Corpus.Read(file), options, save);
            var second = Rewrite(Corpus.Read(file), options, save);
            var small = Rewrite(Corpus.Read(file), options with { ObjectCacheCapacity = 64 }, save);
            var again = Rewrite(first, options, save);

            second.Should().Equal(first, $"two saves of {entry.Name} write the same bytes ({save.CrossReference})");
            small.Should().Equal(first, $"a reader cache of 64 objects gives the bytes the default gives for {entry.Name} ({save.CrossReference})");
            again.Should().Equal(first, $"saving {entry.Name} rewritten writes the same bytes again ({save.CrossReference})");
        }
    }

    public static TheoryData<string> EncryptedDocuments =>
        [.. Corpus.PathsWhere(document => document.Expect.Encrypted)];

    [Theory]
    [MemberData(nameof(EncryptedDocuments))]
    public async Task Encrypted_documents_are_refused_until_m16(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Encrypted_documents_are_refused_until_m16)), $"{entry.Name}: {entry.Expect.Unsupported}");
        // Opened without decryption, which arrives in M16: every save, a full rewrite or an update, is refused, typed, before
        // a byte is written.
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));
        document.IsEncrypted.Should().BeTrue($"{entry.Name} is encrypted");

        await AssertRefusedBeforeTheFirstByte<PdfEncryptedException>(entry, document, Invalidating);
        await AssertRefusedBeforeTheFirstByte<PdfEncryptedException>(entry, document, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
    }

    public static TheoryData<string> DocumentsWithoutCatalog =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && !document.Expect.CatalogRecoverable)];

    [Theory(SkipTestWithoutData = true)]
    [MemberData(nameof(DocumentsWithoutCatalog))]
    public async Task Documents_whose_catalog_no_reader_recovers_are_refused(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Documents_whose_catalog_no_reader_recovers_are_refused)), $"{entry.Name}: {entry.Expect.Unsupported}");
        // A file written without a catalog opens in no reader: every full rewrite is refused, typed, before a byte is
        // written. An update, which writes the file's bytes as they are, is not refused (#654 keeps it out of the update's
        // theory).
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
        document.Catalog.Should().BeNull($"{entry.Name} has no catalog a reader recovers");

        await AssertRefusedBeforeTheFirstByte<PdfWriteException>(entry, document, Invalidating);
    }

    /// <summary>
    /// Saves <paramref name="document"/> with <paramref name="options"/> into a stream, asynchronously, and to a path in an
    /// empty directory, each refused with <typeparamref name="TException"/> and leaving nothing written.
    /// </summary>
    private static async Task AssertRefusedBeforeTheFirstByte<TException>(CorpusDocument entry, PdfDocument document, PdfSaveOptions options)
        where TException : Exception
    {
        var output = new MemoryStream();
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "saved.pdf");

        try
        {
            FluentActions.Invoking(() => document.Save(output, options)).Should().Throw<TException>();
            await FluentActions.Awaiting(() => document.SaveAsync(output, options).AsTask()).Should().ThrowAsync<TException>();
            FluentActions.Invoking(() => document.Save(path, options)).Should().Throw<TException>();

            output.Length.Should().Be(0, $"nothing of {entry.Name} is written");
            directory.GetFileSystemInfos().Should().BeEmpty($"no file, temporary or saved, is left for {entry.Name}");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// The signed committed documents and the forms whose usage rights are a signature, with the signatures each holds as
    /// pyHanko and pdfsig count them in its fields (<c>SignedDocuments</c>, among the referee tests), and each usage rights
    /// signature in <c>/Perms</c>; the unsigned placeholder signs nothing.
    /// </summary>
    public static TheoryData<string, int> SignatureCounts => new()
    {
        { "vendor/us-federal/itext-govinfo-us-code-certified.pdf", 1 },
        { "vendor/fr-licence-ouverte/fop-dictao-dila-signed-joafe-notice.pdf", 1 },
        { "vendor/pyhanko/acrobat-reader-signed-twice.pdf", 2 },
        { "vendor/node-signpdf/skia-chrome74-node-signpdf-reason-contains-trailer.pdf", 1 },
        { "vendor/lu-legilux/antenna-house-legilux-memorial-pades-lta.pdf", 2 },
        { "vendor/lu-legilux/fop22-legilux-memorial-seal-renewed-timestamps.pdf", 3 },
        { "vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf", 1 },
        { "vendor/us-federal/livecycle-irs-1040-2022-xfa-ur3.pdf", 1 },
        { "vendor/fr-licence-ouverte/livecycle-es9-cerfa-14880-xfa-form.pdf", 1 },
        { "vendor/uk-ogl/indesign-acrobat-hmcts-n208-form.pdf", 1 },
        { "vendor/node-signpdf/pdfkit-node-signpdf-unsigned-placeholder.pdf", 0 },
        { "documents/signed/pyhanko-contract-fr-signed.pdf", 1 },
        { "documents/signed/pyhanko-contract-certified-p2-filled-countersigned.pdf", 2 },
        { "documents/signed/pyhanko-contract-certified-p1-dss-doc-timestamp.pdf", 2 },
        { "documents/signed/pyhanko-contract-certified-p2-annotated.pdf", 1 },
        { "documents/signed/pyhanko-contract-certified-p3-annotated.pdf", 1 },
        { "documents/signed/pyhanko-contract-locked-field-changed.pdf", 1 },
        { "documents/signed/pyhanko-contract-shadow-hide.pdf", 1 },
        { "documents/signed/pyhanko-contract-shadow-replace-font.pdf", 1 },
        { "documents/signed/pyhanko-contract-shadow-replace-field.pdf", 1 },
        { "documents/signed/pyhanko-contract-shadow-hide-and-replace.pdf", 1 },
        { "documents/signed/pyhanko-contract-incremental-saving-attack.pdf", 1 },
        { "documents/signed/pyhanko-contract-signature-wrapping.pdf", 1 },
        { "documents/signed/pyhanko-contract-universal-signature-forgery.pdf", 1 },
        { "documents/signed/pyhanko-contract-signature-in-object-stream.pdf", 1 },
    };

    [Theory]
    [MemberData(nameof(SignatureCounts))]
    public void A_full_rewrite_never_breaks_a_signature_in_silence(string file, int signatures)
    {
        var entry = Corpus.Get(file);
        using var original = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
        var output = new MemoryStream();

        if (signatures > 0)
        {
            FluentActions.Invoking(() => original.Save(output)).Should().Throw<PdfSignatureInvalidationException>($"{entry.Name} is signed");
            output.Length.Should().Be(0, $"nothing of {entry.Name} is written before the refusal");
        }

        var result = original.Save(output, new PdfSaveOptions { Signatures = signatures > 0 ? PdfSignaturePolicy.AllowInvalidatingSignatures : PdfSignaturePolicy.ProtectSignatures });
        var reported = result.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteSignatureInvalidated).Select(diagnostic => diagnostic.Message).ToList();

        reported.Should().HaveCount(signatures, $"each signature of {entry.Name} is reported once").And.OnlyHaveUniqueItems();
        output.Length.Should().Be(result.BytesWritten);
    }

    public static TheoryData<string> RemoteSigned => [.. Corpus.RemoteSigned];

    [Theory(SkipTestWithoutData = true)]
    [MemberData(nameof(RemoteSigned))]
    public void A_full_rewrite_reports_each_signature_of_the_remote_documents(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(A_full_rewrite_reports_each_signature_of_the_remote_documents)), $"{entry.Name}: {entry.Expect.Unsupported}");
        // No referee's count is pinned for a remote document: the signature dictionaries the file defines, each with a
        // byte range of four integers, are counted instead.
        using var original = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
        var signatures = 0;

        foreach (var number in original.ObjectNumbers)
        {
            if (original.GetObject(number) is PdfDictionary dictionary && dictionary.Get(PdfName.Get("ByteRange")) is PdfArray { Count: 4 } range
                && range.All(item => item is PdfInteger))
            {
                signatures++;
            }
        }

        var result = original.Save(Stream.Null, Invalidating);
        var reported = result.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteSignatureInvalidated).Select(diagnostic => diagnostic.Message).ToList();

        signatures.Should().BeGreaterThan(0, $"{entry.Name} is signed");
        reported.Should().HaveCount(signatures, $"each signature of {entry.Name} is reported once").And.OnlyHaveUniqueItems();
    }

    public static TheoryData<string> ClaimingPdfA =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.CatalogRecoverable && document.Expect.ClaimsConformance?.StartsWith("PDF/A-", StringComparison.Ordinal) == true)];

    [Theory]
    [MemberData(nameof(ClaimingPdfA))]
    public void A_pdf_a_1_document_is_written_with_a_table_and_no_object_stream_and_its_claim_read_as_veraPDF_reads_it(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(A_pdf_a_1_document_is_written_with_a_table_and_no_object_stream_and_its_claim_read_as_veraPDF_reads_it)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var original = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
        var part = entry.Expect.ClaimsConformance![6] - '0';

        PdfAClaim.Part(original.Catalog!).Should().Be(part, $"{entry.Name} claims {entry.Expect.ClaimsConformance}");

        var result = original.Save(Stream.Null, Invalidating);
        result.Diagnostics.Contains(PdfDiagnosticCode.WriteConformanceLost).Should().BeFalse();

        if (part == 1)
        {
            result.CrossReference.Should().Be(new CrossReferencePlan(Stream: false, ObjectStreams: false), $"{entry.Name} claims PDF/A-1");
        }
    }

    /// <summary>
    /// Saves <paramref name="original"/> with <paramref name="options"/>, invalidating its signatures if it is signed, and
    /// reads the output back: sound, the same pages, the same graph, with the section the save says it wrote.
    /// </summary>
    private static void AssertRoundTrip(CorpusDocument entry, PdfDocument original, PdfSaveOptions options)
    {
        var output = new MemoryStream();
        var signed = IsSigned(entry);
        var result = original.Save(output, options with { Signatures = signed ? PdfSignaturePolicy.AllowInvalidatingSignatures : PdfSignaturePolicy.ProtectSignatures });

        result.Mode.Should().Be(PdfSaveMode.FullRewrite);
        result.BytesWritten.Should().Be(output.Length);
        result.Version.Should().Be(PdfVersion.Create(CorpusVersionTests.Expected(original, result.CrossReference.NeedsPdf15)), $"{entry.Name} is written in the version it declares, raised to the minimum it needs — 1.5 with a cross-reference stream");
        result.Diagnostics.Contains(PdfDiagnosticCode.WriteSignatureInvalidated).Should().Be(signed, $"a signature of {entry.Name} is reported invalidated exactly when the manifest says it is signed");

        using var rewritten = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output.ToArray());
        rewritten.WasRepaired.Should().BeFalse($"{entry.Name} rewritten needs no repair");
        rewritten.Version.Should().Be(result.Version);

        PageTreeWalk.Run(rewritten).PageCount.Should().Be(PageTreeWalk.Run(original).PageCount, $"{entry.Name} keeps its pages");
        PdfGraphComparer.Compare(original, rewritten, result.Diagnostics.Contains(PdfDiagnosticCode.WriteCatalogVersionDropped), RewritesMetadata(result))
            .Should().BeNull($"{entry.Name} keeps its object graph");
        rewritten.Diagnostics.Where(diagnostic => diagnostic.Code.Value.StartsWith("xref.", StringComparison.Ordinal) || diagnostic.Code.Value.StartsWith("syntax.", StringComparison.Ordinal) || diagnostic.Code.Value.StartsWith("header.", StringComparison.Ordinal) || diagnostic.Code.Value.StartsWith("trailer.", StringComparison.Ordinal) || diagnostic.Code.Value.StartsWith("stream.length-", StringComparison.Ordinal))
            .Should().BeEmpty($"{entry.Name} rewritten, every object read, reads with no cross-reference, syntax or stream length diagnostic");

        var sections = rewritten.Reader.Structure.Sections;
        sections.Should().ContainSingle($"{entry.Name} rewritten has one section");
        sections[0].Kind.Should().Be(result.CrossReference.Stream ? IO.XRef.XRefSectionKind.Stream : IO.XRef.XRefSectionKind.Table, $"{entry.Name} is written with the section the save chose");
        rewritten.Reader.Index.Any(row => row.Value.Kind == IO.XRef.XRefEntryKind.Compressed).Should().Be(result.CrossReference.ObjectStreams, $"{entry.Name} has object streams when the save chose them");
    }

    /// <summary>Only the codes of a save that rewrote the metadata: write.metadata-not-moved says it left both forms as they were.</summary>
    internal static bool RewritesMetadata(PdfSaveResult result) =>
        result.Diagnostics.Any(diagnostic => diagnostic.Code.Value is PdfDiagnosticCodes.WriteMetadataMovedToXmp or PdfDiagnosticCodes.WriteMetadataSynchronized or PdfDiagnosticCodes.WriteMetadataConflict);

    /// <summary>The cross-reference output <see cref="PdfCrossReferenceFormat.Auto"/> does not choose for <paramref name="document"/>.</summary>
    private static PdfSaveOptions Other(PdfDocument document)
    {
        var chosen = document.Save(Stream.Null, Invalidating).CrossReference;
        return chosen.Stream
            ? Invalidating with { CrossReference = PdfCrossReferenceFormat.Table, ObjectStreams = PdfObjectStreamMode.Never }
            : Invalidating with { CrossReference = PdfCrossReferenceFormat.Stream, ObjectStreams = PdfObjectStreamMode.Generate };
    }

    private static PdfSaveOptions Invalidating { get; } = new() { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures };

    /// <summary>The manifest features of a document holding a signature over a byte range; a placeholder is not one.</summary>
    private static readonly string[] SignedFeatures =
    [
        "signed-adbe-pkcs7-detached", "signed-adbe-pkcs7-sha1", "signed-adbe-x509-rsa-sha1", "signed-etsi-cades-detached", "signed-pades", "signed-pdf",
        "approval-signature", "cades-detached-signature", "certification-signature", "document-timestamp", "multiple-signatures",
        "pades-b-b", "pades-b-lt", "pades-b-lta", "pades-epes", "usage-rights-ur3", "usage-rights-ur3-signature", "ur3-usage-rights",
    ];

    private static bool IsSigned(CorpusDocument entry) =>
        entry.Features.Any(SignedFeatures.Contains) && !entry.Features.Contains("ur-signature-without-byterange");

    private static byte[] Rewrite(byte[] bytes, PdfReaderOptions options, PdfSaveOptions save)
    {
        using var document = new PdfReader(options).Open(bytes);
        var output = new MemoryStream();
        _ = document.Save(output, save);
        return output.ToArray();
    }
}
