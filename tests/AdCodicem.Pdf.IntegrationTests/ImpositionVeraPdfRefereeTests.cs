using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M09's twelfth slice held to veraPDF: the sheets of a document whose claim veraPDF upholds, borders drawn, keep the claim and veraPDF
/// upholds it, or lose it and the report says so: a claim no reader could trust is never left.
/// </summary>
[Collection(VeraPdfCollection.Name)]
public class ImpositionVeraPdfRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    [Theory]
    [MemberData(nameof(VeraPdfRoundTripTests.Upheld), MemberType = typeof(VeraPdfRoundTripTests))]
    public async Task Sheets_keep_a_claim_verapdf_upholds_or_the_report_says_it_went(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var entry = Corpus.Get(file);
        var sheets = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"imposed-verapdf-{file.Replace('/', '_')}"));
        PdfOperationReport report;

        using (var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken))
        using (var stream = File.Create(sheets))
        {
            var imposer = new PdfImposer(options => options.AsGrid(2, 1).DrawBorders().SaveWith(save => save.AllowInvalidatingSignatures()));
            report = imposer.Write(imposer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken), stream, cancellationToken: TestContext.Current.CancellationToken);
        }

        var claim = entry.Expect.ClaimsConformance!;
        var verdict = await new VeraPdfReferee(referee).VerdictAsync(sheets);

        if (report.Contains(PdfOperationCode.ConformanceClaimRemoved))
        {
            // The levels that ask for a tagged document, which sheets are not.
            claim.Should().Match(level => level.EndsWith('a') || level.StartsWith("PDF/UA", StringComparison.Ordinal), "nothing else loses its claim");
            (verdict is null || verdict.Claim != claim).Should().BeTrue($"{file} claims {claim} no more");
        }
        else
        {
            verdict.Should().Be(new VeraPdfVerdict(claim, true));
        }
    }
}
