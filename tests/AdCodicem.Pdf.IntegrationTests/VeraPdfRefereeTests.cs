namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Pins veraPDF's verdict on every committed document that claims PDF/A conformance: the one the manifest
/// records, the baseline a rewrite or an update is held to — every claim it upheld before, it upholds after.</summary>
[Collection(VeraPdfCollection.Name)]
public class VeraPdfRefereeTests(VeraPdfContainer referee)
{
    private readonly VeraPdfReferee _veraPdf = new(referee);

    public static TheoryData<string> Claiming
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var path in Corpus.PathsWhere(document => document.Origin != "remote" && document.Expect.ConformanceValid is not null))
            {
                data.Add(path);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Claiming))]
    public async Task VeraPdfs_verdict_is_the_one_the_manifest_records(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var expect = Corpus.Get(file).Expect;
        var verdict = await _veraPdf.VerdictAsync(file);

        verdict.Should().Be(new VeraPdfVerdict(expect.ClaimsConformance!, expect.ConformanceValid!.Value));
    }

    [Theory]
    [InlineData("vendor/verapdf/pdfa2b-content-pass.pdf", true)]
    [InlineData("vendor/verapdf/pdfa2b-actions-fail.pdf", false)]
    [InlineData("documents/invoice/chromium-invoice-fr.pdf", false)]
    public async Task A_claim_is_upheld_only_where_veraPDF_finds_it_kept(string file, bool upheld)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        // The invoice claims nothing, and is checked as PDF/A-1b, veraPDF's default, which it fails.
        (await _veraPdf.IsUpheldAsync(file)).Should().Be(upheld);
    }
}
