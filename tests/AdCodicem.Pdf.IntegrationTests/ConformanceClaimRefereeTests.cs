using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's seventh slice held to veraPDF: a document merged from PDF/A parts keeps the base's claim only where veraPDF upholds
/// it, and otherwise carries none and reports its removal — never a claim veraPDF rejects —, the document information the
/// caller gives included (#1037).
/// </summary>
[Collection(VeraPdfCollection.Name)]
public class ConformanceClaimRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    private readonly VeraPdfReferee _veraPdf = new(referee);

    /// <summary>
    /// The milestone's pairs — one profile under one identifier, the same under another, two different profiles — and parts
    /// that agree, each claim's part and level kept: PDF/A-1b to PDF/A-4, a document merged with itself among them.
    /// </summary>
    public static TheoryData<string, string> Pairs => new()
    {
        { "vendor/pdf-association/pdflib-pps-kraxi-pdfa2a-pdfua1-invoice.pdf", "vendor/eu-publications/pdflib-oj-exchange-rates-greek.pdf" },
        { "vendor/eu-publications/pdflib-oj-exchange-rates-greek.pdf", "vendor/eu-publications/3heights-eu-consolidated-regulation-2026.pdf" },
        { "vendor/verapdf/pdfa1b-annotations-pass.pdf", "vendor/verapdf/pdfa2b-content-pass.pdf" },
        { "vendor/zugferd/mustang-zugferd2-en16931-invoice.pdf", "vendor/zugferd/mustang-zugferd1-basic-invoice.pdf" },
        { "vendor/opf-format-corpus/pdfmaker9-word-distiller-pdfa1b-test-document.pdf", "vendor/opf-format-corpus/acrobat11-image-conversion-pdfa1b-image.pdf" },
        { "vendor/verapdf/pdfa2b-content-pass.pdf", "vendor/verapdf/pdfa2b-content-pass.pdf" },
        { "documents/archival/pikepdf-metadata-report-pdfa2b.pdf", "documents/archival/libreoffice-report-pdfa2b.pdf" },
        { "documents/archival/pikepdf-metadata-report-pdfa2b.pdf", "documents/contract/chromium-contract-fr.pdf" },
        { "vendor/docentric/fop-factur-x-visualization.pdf", "vendor/docentric/fop-factur-x-visualization.pdf" },
        { "vendor/verapdf/pdfa4-metadata-pass.pdf", "vendor/verapdf/pdfa4-metadata-pass.pdf" },
    };

    [Theory]
    [MemberData(nameof(Pairs))]
    public async Task A_claim_kept_is_one_veraPDF_upholds_and_one_removed_is_reported(string first, string second)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var merged = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"claims-{Path.GetFileNameWithoutExtension(first)}+{Path.GetFileNameWithoutExtension(second)}.pdf"));
        ConformanceClaims claims;
        PdfSaveResult result;

        using (var one = new PdfReader().Open(Corpus.PathOf(first), cancellationToken: TestContext.Current.CancellationToken))
        using (var two = first == second ? null : new PdfReader().Open(Corpus.PathOf(second), cancellationToken: TestContext.Current.CancellationToken))
        {
            claims = ClaimsOf(one);
            claims.PdfA.Should().NotBeNull($"{first} is a PDF/A part");
            PageAssemblyWriter.Part[] parts = [Whole(one), Whole(two ?? one)];
            using var stream = File.Create(merged);
            result = PageAssemblyWriter.Write(parts, stream, null, default);
        }

        ConformanceClaims kept;

        using (var document = new PdfReader().Open(merged, cancellationToken: TestContext.Current.CancellationToken))
        {
            kept = ClaimsOf(document);
        }

        var removed = result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => entry.Message).ToList();

        if (kept.PdfA is not null)
        {
            kept.PdfA.Should().Be(claims.PdfA, "a claim kept is the base's");
            (await _veraPdf.VerdictAsync(merged)).Should().Be(new VeraPdfVerdict(kept.PdfA, true), $"veraPDF upholds the {kept.PdfA} claim the merge kept");
        }
        else
        {
            removed.Should().Contain(message => message.Contains(claims.PdfA!, StringComparison.Ordinal), "a claim removed is reported");
        }

        // No merge here keeps a PDF/UA claim — one part makes none, or the output carries no structure yet —: its removal is reported.
        kept.PdfUA.Should().BeNull();
        removed.Should().HaveCount((kept.PdfA is null ? 1 : 0) + (claims.PdfUA is null ? 0 : 1));
    }

    /// <summary>
    /// A PDF/A-3u invoice and its signed twin, whose original the volume attaches (#1209): PDF/A-3 admits any embedded file, so
    /// that the claim stays, in an assembly and in the unpacking of a portfolio.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_claim_kept_beside_the_original_of_a_signed_part_is_one_veraPDF_upholds(bool portfolio)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var invoice = Corpus.PathOf("vendor/zugferd/mustang-zugferd2-en16931-invoice.pdf");
        var signed = Corpus.PathOf("documents/signed/pyhanko-zugferd2-invoice-pdfa3u-signed.pdf");
        var volume = output.PathOf($"signed-original-{(portfolio ? "unpacked" : "assembled")}.pdf");
        PdfOperationReport written;

        using (var stream = File.Create(volume))
        {
            if (portfolio)
            {
                using var document = new PdfReader().Open(PortfolioOf(invoice, signed), cancellationToken: token);
                var unpacker = new PdfUnpacker();
                using var plan = unpacker.Analyze(document, cancellationToken: token);
                written = unpacker.Write(plan, stream, cancellationToken: token);
            }
            else
            {
                var assembler = new PdfAssembler(new PdfAssemblyOptions { SignedParts = PdfSignedPartPolicy.AttachOriginal });
                written = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromFile(invoice), PdfAssemblyPart.FromFile(signed)], cancellationToken: token), stream, cancellationToken: token);
            }
        }

        written.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.SignatureNotCarried)
            .And.NotContain(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved);

        using (var document = new PdfReader().Open(volume, cancellationToken: token))
        {
            document.Attachments.Should().Contain(attachment => attachment.Page != null, "the signed part's first page names its original");
        }

        (await _veraPdf.VerdictAsync(volume)).Should().Be(new VeraPdfVerdict("PDF/A-3u", true), "veraPDF upholds the claim, the original attached");
    }

    /// <summary>A portfolio of <paramref name="files"/>, with no page of its own.</summary>
    private static byte[] PortfolioOf(params string[] files)
    {
        var builder = new TestPdfBuilder();
        var names = new System.Text.StringBuilder();

        for (var i = 0; i < files.Length; i++)
        {
            var (specification, stream) = (10 + (2 * i), 11 + (2 * i));
            _ = builder.WithObject(specification, $"<< /Type /Filespec /F (file{i}.pdf) /UF (file{i}.pdf) /EF << /F {stream} 0 R >> >>")
                .Stream(stream, "/Type /EmbeddedFile /Subtype /application#2Fpdf", File.ReadAllBytes(files[i]));
            _ = names.Append(CultureInfo.InvariantCulture, $"(file{i}.pdf) {specification} 0 R ");
        }

        return builder
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Collection << >> /Names << /EmbeddedFiles << /Names [{names}] >> >> >>")
            .WithObject(2, "<< /Type /Pages /Count 0 /Kids [] >>")
            .BuildClassic(1);
    }

    /// <summary>
    /// PDF/A parts of each part of the standard veraPDF checks, each given twice, so that the claim holds (#1037): a PDF/A-4
    /// file whose catalog has <c>/PieceInfo</c> among them, which lacks the <c>/Info</c> beside it that the date given writes.
    /// </summary>
    public static TheoryData<string> Claiming =>
    [
        "vendor/verapdf/pdfa1b-annotations-pass.pdf",
        "vendor/verapdf/pdfa2b-content-pass.pdf",
        "documents/archival/pikepdf-metadata-report-pdfa2b.pdf",
        "vendor/zugferd/mustang-zugferd2-en16931-invoice.pdf",
        "vendor/verapdf/pdfa4-metadata-pass.pdf",
        "vendor/verapdf/pdf20-version-mismatch.pdf",
    ];

    [Theory]
    [MemberData(nameof(Claiming))]
    public async Task A_claim_kept_beside_the_caller_s_document_information_is_one_veraPDF_upholds(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var merged = output.PathOf($"information-{Path.GetFileNameWithoutExtension(file)}.pdf");
        var information = new PdfDocumentInformation
        {
            Title = "Dossier de plaidoirie",
            Author = "Cabinet Martin; Associés",
            Subject = "Pièces",
            Keywords = "dossier, pièces",
            Creator = "Word",
            Producer = "AdCodicem.Pdf",
            CreationDate = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.FromHours(1)),
            ModificationDate = new DateTimeOffset(2026, 12, 18, 9, 30, 0, TimeSpan.FromHours(1)),
        };
        var assembler = new PdfAssembler(new PdfAssemblyOptions { Information = information });
        var plan = assembler.Analyze([PdfAssemblyPart.FromFile(Corpus.PathOf(file)), PdfAssemblyPart.FromFile(Corpus.PathOf(file))], cancellationToken: token);

        using (var stream = File.Create(merged))
        {
            _ = assembler.Write(plan, stream, cancellationToken: token);
        }

        ConformanceClaims kept;

        using (var document = new PdfReader().Open(merged, cancellationToken: token))
        {
            kept = ClaimsOf(document);
        }

        kept.PdfA.Should().NotBeNull($"{file} given twice keeps its claim");
        (await _veraPdf.VerdictAsync(merged)).Should().Be(new VeraPdfVerdict(kept.PdfA, true), $"veraPDF upholds the {kept.PdfA} claim beside the document information given, its two forms in step");
    }

    /// <summary>
    /// The PDF/A-1b report given twice with its own packet, whose default title the caller emptied and translated (#1037):
    /// the document information's title takes the empty value's place, beside the caller's or alone, and the two forms agree.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_claim_kept_beside_a_packet_given_whose_default_title_is_empty_is_one_veraPDF_upholds(bool information)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string File = "vendor/opf-format-corpus/pdfmaker9-word-distiller-pdfa1b-test-document.pdf";
        var token = TestContext.Current.CancellationToken;
        var merged = output.PathOf($"translated-{(information ? "information" : "packet")}.pdf");
        string packet;

        using (var document = new PdfReader().Open(Corpus.PathOf(File), cancellationToken: token))
        {
            packet = System.Text.Encoding.UTF8.GetString(PdfFilterPipeline.Decode((PdfStream)document.Catalog!.Get(PdfName.Metadata)!, null).Span);
        }

        var translated = packet.Replace(
            "<rdf:li xml:lang=\"x-default\">This is a test document</rdf:li>",
            "<rdf:li xml:lang=\"x-default\"></rdf:li><rdf:li xml:lang=\"fr\">Document de test</rdf:li>",
            StringComparison.Ordinal);
        translated.Should().NotBe(packet, "the report's packet holds its title in its default language");
        var options = new PdfAssemblyOptions
        {
            Metadata = System.Text.Encoding.UTF8.GetBytes(translated),
            Information = information ? new PdfDocumentInformation { Title = "Dossier de plaidoirie" } : null,
        };
        var assembler = new PdfAssembler(options);
        var plan = assembler.Analyze([PdfAssemblyPart.FromFile(Corpus.PathOf(File)), PdfAssemblyPart.FromFile(Corpus.PathOf(File))], cancellationToken: token);

        using (var stream = System.IO.File.Create(merged))
        {
            _ = assembler.Write(plan, stream, cancellationToken: token);
        }

        ConformanceClaims kept;

        using (var document = new PdfReader().Open(merged, cancellationToken: token))
        {
            kept = ClaimsOf(document);
        }

        kept.PdfA.Should().Be("PDF/A-1b", "the packet given claims what every part claims");
        (await _veraPdf.VerdictAsync(merged)).Should().Be(new VeraPdfVerdict(kept.PdfA, true), "veraPDF upholds the claim, the dictionary's title in the packet's default language");
    }

    private static PageAssemblyWriter.Part Whole(PdfDocument document) => new(document, [.. Enumerable.Range(0, document.Pages.Count)]);

    /// <summary>The claims of a document's packet, none where it has none or it does not parse.</summary>
    private static ConformanceClaims ClaimsOf(PdfDocument document) =>
        document.Catalog!.Get(PdfName.Metadata) is PdfStream metadata
            && XmpPacketReader.Read(PdfFilterPipeline.Decode(metadata, null).Span, out _) is { } packet
            ? ConformanceClaims.Of(packet)
            : ConformanceClaims.None;
}
