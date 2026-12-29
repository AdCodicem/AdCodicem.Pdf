namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>M09's case file held to veraPDF: the piece whose PDF/UA-1 claim it upholds keeps it once stamped, a separator page before it.</summary>
[Collection(VeraPdfCollection.Name)]
public class ExhibitVeraPdfRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task A_tagged_piece_keeps_its_claim()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = output.PathOf("exhibit-ua1.pdf");
        ExhibitSet.EachDocument((file, document, _) =>
        {
            if (file == ExhibitSet.Tagged)
            {
                document.Save(path).Report.Entries.Should().BeEmpty();
            }
        });

        // Clause 5, the claim itself, among the rules.
        (await new VeraPdfReferee(referee).FailedUaRulesAsync(path)).Should().BeEmpty();
    }
}
