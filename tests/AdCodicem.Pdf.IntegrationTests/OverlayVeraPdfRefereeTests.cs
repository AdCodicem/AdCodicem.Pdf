using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// A letterhead under the pages of the documents whose claim veraPDF upholds (M09, slice 6): one that conforms to nothing itself, but whose
/// fonts are embedded and whose colors are the device's, breaks no claim but PDF/A-1's, which asks more of a font.
/// </summary>
[Collection(VeraPdfCollection.Name)]
public class OverlayVeraPdfRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    public static TheoryData<string> Upheld =>
        [.. VeraPdfRoundTripTests.Upheld.Select(row => row.Data).Where(file => !Corpus.Get(file).Expect.ClaimsConformance!.StartsWith("PDF/A-1", StringComparison.Ordinal))];

    [Theory]
    [MemberData(nameof(Upheld))]
    public async Task A_letterhead_under_a_page_leaves_a_claim_verapdf_upholds(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var entry = Corpus.Get(file);
        var path = output.PathOf($"overlay-verapdf-{file.Replace('/', '_')}");

        bool states;

        using (var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken))
        using (var letterhead = new PdfReader().Open(Corpus.PathOf("documents/report/chromium-letterhead-fr.pdf"), cancellationToken: TestContext.Current.CancellationToken))
        {
            states = document.Catalog!.Get(PdfName.Get("Lang")) is not null;
            new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).Under().Build());
            _ = document.Save(path, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
        }

        var veraPdf = new VeraPdfReferee(referee);
        (await veraPdf.VerdictAsync(path)).Should().Be(new VeraPdfVerdict(entry.Expect.ClaimsConformance!, true));

        // An artifact whose form holds the letterhead's own marked content adds no fault to what a tagged document had, but the one any
        // text adds, an artifact's too, where the catalog states no language.
        var before = (await veraPdf.FailedUaRulesAsync(Corpus.PathOf(file))).Keys.ToHashSet();

        if (!states)
        {
            _ = before.Add("7.2-34");
        }

        (await veraPdf.FailedUaRulesAsync(path)).Keys.Should().BeSubsetOf(before);
    }
}
