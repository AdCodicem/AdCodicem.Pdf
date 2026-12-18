using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The insertion in place (#1038) held to veraPDF: the German chapter of <see cref="TaggedVolume"/>, the invoice inserted
/// between its pages and the form after its last, fails no rule of veraPDF's PDF/UA-1 profile that none of the three failed,
/// saved as a full rewrite or as an incremental update.
/// </summary>
[Collection(VeraPdfCollection.Name)]
public class PageInsertVeraPdfRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    private readonly VeraPdfReferee _veraPdf = new(referee);

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public async Task Tagged_pages_inserted_in_place_fail_no_PDF_UA_rule_their_documents_passed(PdfSaveMode mode)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var edited = output.PathOf($"tagged-insertion-{mode}.pdf");
        TaggedVolume.InsertInPlace(edited, mode);
        var before = new HashSet<string>(StringComparer.Ordinal);

        foreach (var file in TaggedVolume.Files)
        {
            before.UnionWith((await _veraPdf.FailedUa1RulesAsync(file)).Keys);
        }

        var after = await _veraPdf.FailedUa1RulesAsync(edited);

        after.Keys.Where(rule => !before.Contains(rule)).Should().BeEmpty(
            $"the document fails only what one of the three failed; it fails {string.Join("; ", after.Select(rule => $"{rule.Key}, {rule.Value}"))}");
    }
}
