using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M07's pruning held to poppler's rendering: the first pages of each committed document, each extracted alone and all of them together, show the same
/// pixels with the resources they do not use left behind as with every one kept — an image, a shading or a color space lost
/// changes them, where it changes no text.
/// </summary>
[Collection(RefereeCollection.Name)]
public class ResourceUsageRenderingTests(RefereeContainer referee, RefereeOutput output)
{
    private const int PagesPerDocument = 3;

    private const string Script = """
        while IFS='|' read -r name pruned whole; do
          pdftoppm -r 50 "$pruned" > /tmp/pruned.ppm 2> /dev/null
          pdftoppm -r 50 "$whole" > /tmp/whole.ppm 2> /dev/null
          same=0; cmp -s /tmp/pruned.ppm /tmp/whole.ppm && same=1
          drawn=0; test -s /tmp/whole.ppm && drawn=1
          echo "$name|$same|$drawn"
        done < "$1"
        """;

    [Fact]
    public async Task Pages_extracted_without_the_resources_they_do_not_use_look_the_same()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var list = new StringBuilder();
        var compared = 0;

        foreach (var file in Corpus.PathsWhere(document =>
                     document.Origin != "remote" && document.Expect.Pages is > 0 && document.Expect.CatalogRecoverable && !document.Expect.Encrypted))
        {
            using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: token);

            var first = Enumerable.Range(0, Math.Min(PagesPerDocument, document.Pages.Count)).ToArray();

            // Together, the last first: what one page finds of what they share holds for the next.
            int[][] extractions = first.Length > 1 ? [.. first.Select(page => new[] { page }), [.. first.Reverse()]] : [first];

            foreach (var pages in extractions)
            {
                list.Append(file).Append(", pages ").AppendJoin(' ', pages)
                    .Append('|').Append(referee.Map(Extract(document, pages, prune: true, file)))
                    .Append('|').Append(referee.Map(Extract(document, pages, prune: false, file))).Append('\n');
                compared++;
            }
        }

        var listed = output.PathOf("usage-rendering-list.txt");
        await File.WriteAllTextAsync(listed, list.ToString(), token);
        var (exitCode, stdout, stderr) = await referee.RunAsync("sh", "-c", Script, "judge", referee.Map(listed));
        exitCode.Should().Be(0, stderr);

        var judged = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split('|')).ToList();
        judged.Should().HaveCount(compared);
        judged.Where(line => line[1] != "1").Select(line => line[0]).Should().BeEmpty("a page shows what it showed");
        judged.Count(line => line[2] == "1").Should().BeGreaterThan(compared * 9 / 10, "poppler draws the pages compared");
    }

    private string Extract(PdfDocument document, int[] pages, bool prune, string file)
    {
        var path = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"rendering-{(prune ? "pruned" : "whole")}-{string.Join('-', pages)}-{file.Replace('/', '_')}"));
        using var stream = File.Create(path);
        _ = document.Pages.Extract(stream, [.. pages.Select(page => (PdfPageIndex)page)], new PdfSaveOptions { PruneResources = prune, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        return path;
    }
}
