using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's seventh slice held to veraPDF: a document merged from PDF/A parts keeps the base's claim only where veraPDF upholds
/// it, and otherwise carries none and reports its removal — never a claim veraPDF rejects.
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

    private static PageAssemblyWriter.Part Whole(PdfDocument document) => new(document, [.. Enumerable.Range(0, document.Pages.Count)]);

    /// <summary>The claims of a document's packet, none where it has none or it does not parse.</summary>
    private static ConformanceClaims ClaimsOf(PdfDocument document) =>
        document.Catalog!.Get(PdfName.Metadata) is PdfStream metadata
            && XmpPacketReader.Read(PdfFilterPipeline.Decode(metadata, null).Span, out _) is { } packet
            ? ConformanceClaims.Of(packet)
            : ConformanceClaims.None;
}
