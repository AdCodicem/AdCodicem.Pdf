namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's ninth slice held to veraPDF: the three PDF/UA-1 documents of <see cref="TaggedVolume"/>, merged, fail no rule of its
/// PDF/UA-1 profile that none of them failed.
/// </summary>
[Collection(VeraPdfCollection.Name)]
public class StructureVeraPdfRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    /// <summary>
    /// The rules on catalog entries no merge carries yet — <c>/Metadata</c> (7.1-8) and <c>/ViewerPreferences</c>'s
    /// <c>/DisplayDocTitle</c> (7.1-10), M06's seventh slice —, set aside until it lands (#921).
    /// </summary>
    private static readonly HashSet<string> AwaitingTheCatalog = new(StringComparer.Ordinal) { "7.1-8", "7.1-10" };

    private readonly VeraPdfReferee _veraPdf = new(referee);

    [Fact]
    public async Task Merged_tagged_documents_fail_no_PDF_UA_rule_their_parts_passed()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var volume = output.PathOf("tagged-volume.pdf");
        TaggedVolume.Write(volume);
        var before = new HashSet<string>(AwaitingTheCatalog, StringComparer.Ordinal);

        foreach (var file in TaggedVolume.Files)
        {
            before.UnionWith((await _veraPdf.FailedUa1RulesAsync(file)).Keys);
        }

        var after = await _veraPdf.FailedUa1RulesAsync(volume);

        after.Keys.Where(rule => !before.Contains(rule)).Should().BeEmpty(
            $"the volume fails only what a part failed; it fails {string.Join("; ", after.Select(rule => $"{rule.Key}, {rule.Value}"))}");
    }
}
