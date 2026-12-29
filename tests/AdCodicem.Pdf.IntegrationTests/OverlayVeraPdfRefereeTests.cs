using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// A tagged letterhead that claims nothing under the pages of the documents whose claim veraPDF upholds (M09, slice 6): the claim goes, which
/// nothing says it holds to, and the page's content stays as accessible as it was. One that claims as much is
/// <see cref="VeraPdfStampRefereeTests"/>'.
/// </summary>
[Collection(VeraPdfCollection.Name)]
public class OverlayVeraPdfRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    public static TheoryData<string> Upheld => VeraPdfRoundTripTests.Upheld;

    [Theory]
    [MemberData(nameof(Upheld))]
    public async Task A_tagged_letterhead_under_a_page_adds_no_fault_to_what_assistive_technology_reads(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var entry = Corpus.Get(file);
        var path = output.PathOf($"overlay-verapdf-{file.Replace('/', '_')}");

        bool states;

        using (var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken))
        using (var letterhead = new PdfReader().Open(Corpus.PathOf("documents/report/chromium-letterhead-fr.pdf"), cancellationToken: TestContext.Current.CancellationToken))
        {
            states = document.Catalog!.Get(PdfName.Get("Lang")) is not null;
            new PdfStamper(null, options => options.RemoveBrokenClaims()).Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).Under().Build());
            _ = document.Save(path, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
        }

        var veraPdf = new VeraPdfReferee(referee);
        (await veraPdf.IsUpheldAsync(path)).Should().BeFalse("the claim went with the letterhead");

        // An artifact whose form holds the letterhead's own marked content adds no fault to what a tagged document had, but the one any
        // text adds, an artifact's too, where the catalog states no language.
        var before = (await veraPdf.FailedUaRulesAsync(Corpus.PathOf(file))).Keys.ToHashSet();

        // What says that a document claims PDF/UA, which goes with the claim.
        _ = before.Add("5-1");

        if (!states)
        {
            _ = before.Add("7.2-34");
        }

        (await veraPdf.FailedUaRulesAsync(path)).Keys.Should().BeSubsetOf(before);
    }
}
