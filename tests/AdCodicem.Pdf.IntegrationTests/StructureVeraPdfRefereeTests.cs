using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's ninth slice held to veraPDF: the three PDF/UA-1 documents of <see cref="TaggedVolume"/>, merged — each whole, or page
/// by page —, fail no rule of its PDF/UA-1 profile that none of them failed, nor does a LiveCycle form copied whole.
/// </summary>
[Collection(VeraPdfCollection.Name)]
public class StructureVeraPdfRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    private readonly VeraPdfReferee _veraPdf = new(referee);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Merged_tagged_documents_fail_no_PDF_UA_rule_their_parts_passed(bool paged)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var volume = output.PathOf(paged ? "tagged-volume-paged.pdf" : "tagged-volume.pdf");
        TaggedVolume.Write(volume, paged);
        var before = new HashSet<string>(StringComparer.Ordinal);

        foreach (var file in TaggedVolume.Files)
        {
            before.UnionWith((await _veraPdf.FailedUa1RulesAsync(file)).Keys);
        }

        var after = await _veraPdf.FailedUa1RulesAsync(volume);

        after.Keys.Where(rule => !before.Contains(rule)).Should().BeEmpty(
            $"the volume fails only what a part failed; it fails {string.Join("; ", after.Select(rule => $"{rule.Key}, {rule.Value}"))}");
    }

    [Fact]
    public async Task A_form_whose_widgets_elements_its_tree_does_not_reach_fails_no_PDF_UA_rule_it_passed_once_copied()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string Form = "vendor/us-federal/livecycle-irs-1040-2022-xfa-ur3.pdf";
        var copy = output.PathOf("irs-1040-copied.pdf");

        using (var document = new PdfReader().Open(Corpus.PathOf(Form), cancellationToken: TestContext.Current.CancellationToken))
        using (var stream = File.Create(copy))
        {
            _ = document.Pages.Extract(
                stream, [.. Enumerable.Range(0, document.Pages.Count).Select(page => (PdfPageIndex)page)], cancellationToken: TestContext.Current.CancellationToken);
        }

        var before = await _veraPdf.FailedUa1RulesAsync(Form);
        var after = await _veraPdf.FailedUa1RulesAsync(copy);

        // 7.18.4-1 above all: each widget stays nested in its Form element, which the parent tree alone names.
        after.Keys.Where(rule => !before.ContainsKey(rule)).Should().BeEmpty(
            $"the copy fails only what the form failed; it fails {string.Join("; ", after.Select(rule => $"{rule.Key}, {rule.Value}"))}");
    }
}
