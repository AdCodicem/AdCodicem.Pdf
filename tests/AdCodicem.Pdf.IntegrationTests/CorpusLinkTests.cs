using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>M07's links between pieces on the corpus: those a split makes lead from a part's file to another's, read by pikepdf and pdf.js.</summary>
[Collection(PythonRefereeCollection.Name)]
public class CorpusLinkTests(PythonRefereeContainer referee, PdfJsRefereeContainer viewer, RefereeOutput output) : IClassFixture<PdfJsRefereeContainer>
{
    [Fact]
    public async Task Links_across_parts_become_remote()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string file = "vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf";
        var pikepdf = new PikepdfReferee(referee);
        var source = (await pikepdf.NavigationAsync(Corpus.PathOf(file)))[0].View;
        var parts = CorpusSplitTests.Split(output, file, PdfSplitStrategy.ByOutline(), "links");
        string[] paths = [.. parts.Select(part => part.Path)];
        var internals = await pikepdf.NavigationAsync(paths);
        var remotes = await pikepdf.RemoteLinksAsync(paths);
        var holder = new Dictionary<int, int>();

        foreach (var (part, _) in parts)
        {
            foreach (var page in part.Pages)
            {
                holder.Add((int)page, part.Index);
            }
        }

        var (crossing, total) = (0, 0);

        for (var at = 0; at < parts.Count; at++)
        {
            var pages = parts[at].Part.Pages;
            remotes[at].Problems.Should().Be(0, parts[at].Part.Title);
            var remote = remotes[at].Links.ToLookup(link => link.Page);

            for (var page = 0; page < pages.Count; page++)
            {
                var across = remote[page].GetEnumerator();
                var (before, after) = (source.Links[(int)pages[page]], internals[at].View.Links[page]);
                after.Should().HaveCount(before.Count, "no link is lost");

                for (var link = 0; link < before.Count; link++)
                {
                    if (before[link].Page is not { } target)
                    {
                        after[link].Should().Be(before[link]);
                        continue;
                    }

                    total++;
                    var held = holder[target];

                    if (held == at)
                    {
                        after[link].Page.Should().Be(target - (int)pages[0]);
                        continue;
                    }

                    crossing++;
                    across.MoveNext().Should().BeTrue("the link leads to another file");
                    across.Current.File.Should().Be(parts[held].Part.FileName);
                    remotes[held].Names.Should().Contain(across.Current.Name!, target - (int)parts[held].Part.Pages[0]);
                }

                across.MoveNext().Should().BeFalse();
            }
        }

        total.Should().Be(80);
        crossing.Should().BeGreaterThan(0);

        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var views = await new PdfJsReferee(viewer).NavigationAsync(paths);

        for (var at = 0; at < parts.Count; at++)
        {
            views[at].Links.SelectMany(links => links).Count(link => link.Uri is { } uri && parts.Any(part => uri.StartsWith(part.Part.FileName + "#", StringComparison.Ordinal)))
                .Should().Be(remotes[at].Links.Count, string.Create(CultureInfo.InvariantCulture, $"pdf.js opens the same files from part {at + 1}"));
        }
    }
}
