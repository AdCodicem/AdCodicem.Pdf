using System.Globalization;
using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's fifth slice held to qpdf: the manifest's labels are the ones qpdf gives the corpus, each labeled document, edited
/// and saved, is labeled by qpdf page by page as the reader labels it, and the labeled documents the milestone names, merged
/// under each page-label plan, are labeled as the plan asks.
/// </summary>
/// <remarks>
/// The documents are written first, then labeled in one run of the container — a script over the list —, not one run each:
/// the step's time bound is the project's CPU budget.
/// </remarks>
[Collection(RefereeCollection.Name)]
public class PageLabelRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    private const string Script = """
        while IFS='|' read -r name path password; do
          printf '%s|' "$name"
          qpdf --json=2 --json-key=pages --password="$password" "$path" 2>/dev/null | tr -d '\n'
          echo
        done < "$1"
        """;

    [Fact]
    public async Task Qpdf_labels_the_corpus_as_the_manifest_records()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var list = new StringBuilder();
        var expected = new Dictionary<string, string[]>(StringComparer.Ordinal);

        foreach (var file in Corpus.PathsWhere(document => document.Expect.PageLabels is not null))
        {
            if (File.Exists(Corpus.PathOf(file)))
            {
                var entry = Corpus.Get(file);
                expected.Add(file, entry.Expect.PageLabels!);
                list.Append(file).Append('|').Append(RefereeContainer.PathInContainer(file)).Append('|').Append(entry.Expect.Password).Append('\n');
            }
        }

        (await LabelAsync(list)).Should().BeEquivalentTo(expected, options => options.WithStrictOrderingFor(labels => labels), "the manifest records qpdf's labels");
    }

    [Fact]
    public async Task Qpdf_labels_each_page_an_edit_left_as_the_reader_does()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var list = new StringBuilder();
        var expected = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var index = 0;

        foreach (var file in Corpus.PathsWhere(document =>
                     document.Origin != "remote" && document.Expect.PageLabels is not null && !document.Expect.Encrypted))
        {
            var options = CorpusOptions.For(Corpus.Get(file));
            var mode = index++ % 2 == 0 ? PdfSaveMode.FullRewrite : PdfSaveMode.Incremental;
            var written = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"labels-{mode}-{Path.GetFileNameWithoutExtension(file)}.pdf"));

            using (var document = new PdfReader(options).Open(Corpus.PathOf(file), cancellationToken: token))
            {
                var pages = document.Pages;
                pages.Move((PdfPageIndex)(pages.Count - 1), (PdfPageIndex)0);

                if (pages.Count > 1)
                {
                    pages.RemoveAt((PdfPageIndex)1);
                }

                pages.InsertBlank((PdfPageIndex)1, PdfRectangle.Letter);
                _ = document.Save(written, new PdfSaveOptions { Mode = mode, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: token);
            }

            using (var saved = new PdfReader(options).Open(written, cancellationToken: token))
            {
                var labels = saved.Pages.Labels;
                expected.Add(file, [.. Enumerable.Range(0, saved.Pages.Count).Select(page => labels.GetLabel((PdfPageIndex)page))]);
            }

            list.Append(file).Append('|').Append(referee.Map(written)).Append("|\n");
        }

        (await LabelAsync(list)).Should().BeEquivalentTo(expected, options => options.WithStrictOrderingFor(labels => labels), "qpdf labels the pages the edits left as the reader does");
    }

    [Fact]
    public async Task Qpdf_labels_the_merged_sets_as_each_plan_asks()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var list = new StringBuilder();
        var expected = new Dictionary<string, string[]>(StringComparer.Ordinal);

        foreach (var (name, settings, labels) in MergedSets())
        {
            var written = output.PathOf($"labels-merged-{name}.pdf");
            await File.WriteAllBytesAsync(written, MergedSet(settings), TestContext.Current.CancellationToken);
            expected.Add(name, labels);
            list.Append(name).Append('|').Append(referee.Map(written)).Append("|\n");
        }

        (await LabelAsync(list)).Should().BeEquivalentTo(expected, options => options.WithStrictOrderingFor(labels => labels), "qpdf labels each merged set as its plan asks");
    }

    /// <summary>
    /// The labeled documents M06's acceptance names: labels from index 7 only, lower roman then decimal from 78; a redundant
    /// second range; a UTF-16LE prefix; 56 pages in one decimal range.
    /// </summary>
    internal static readonly string[] MergedFiles =
    [
        "vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf",
        "vendor/docentric/fop-factur-x-visualization.pdf",
        "vendor/pdf-association/handwritten-utf16le-strings.pdf",
        "vendor/opf-format-corpus/distiller952-pscript5-kb-pdf-risk-inventory.pdf",
    ];

    /// <summary>The merged set under each plan, with the labels the plan asks for, from the manifest.</summary>
    internal static IEnumerable<(string Name, AssemblySettings Settings, string[] Labels)> MergedSets()
    {
        var pages = MergedFiles.Select(file => Corpus.Get(file).Expect.Pages!.Value).ToArray();
        string[] prefixes = ["A-", "Annexe 2-", string.Empty, "D-"];

        yield return ("keep", AssemblySettings.Default, [.. MergedFiles.SelectMany(file => Corpus.Get(file).Expect.PageLabels!)]);
        yield return (
            "continuous",
            AssemblySettings.Default with { PageLabels = PdfPageLabelPlan.Continuous },
            [.. Enumerable.Range(1, pages.Sum()).Select(page => page.ToString(CultureInfo.InvariantCulture))]);
        yield return (
            "per-part",
            AssemblySettings.Default with { PageLabels = PdfPageLabelPlan.PerPart, PageLabelPrefixes = prefixes },
            [.. pages.SelectMany((count, part) => Enumerable.Range(1, count).Select(page => prefixes[part] + page.ToString(CultureInfo.InvariantCulture)))]);
    }

    /// <summary>Merges <see cref="MergedFiles"/> whole, in order, under <paramref name="settings"/>.</summary>
    internal static byte[] MergedSet(AssemblySettings settings)
    {
        var documents = MergedFiles.Select(file => new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file))).ToArray();

        try
        {
            using var stream = new MemoryStream();
            _ = PageAssemblyWriter.Write(
                [.. documents.Select(document => new PageAssemblyWriter.Part(document, [.. Enumerable.Range(0, document.Pages.Count)]))],
                stream,
                null,
                default,
                settings);
            return stream.ToArray();
        }
        finally
        {
            foreach (var document in documents)
            {
                document.Dispose();
            }
        }
    }

    /// <summary>Runs qpdf over the listed files, <c>name|path|password</c> a line, and writes out the labels it gives each.</summary>
    private async Task<Dictionary<string, string[]>> LabelAsync(StringBuilder list)
    {
        var token = TestContext.Current.CancellationToken;
        var listed = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"labels-list-{Guid.NewGuid():N}.txt"));
        await File.WriteAllTextAsync(listed, list.ToString(), token);
        var (exitCode, stdout, stderr) = await referee.RunAsync("sh", "-c", Script, "label", referee.Map(listed));
        exitCode.Should().Be(0, stderr);

        var labeled = new Dictionary<string, string[]>(StringComparer.Ordinal);

        foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var bar = line.IndexOf('|', StringComparison.Ordinal);
            var name = line[..bar];
            var answer = line[(bar + 1)..];
            answer.Should().NotBeEmpty($"qpdf reads {name}");
            using var json = JsonDocument.Parse(answer);
            labeled.Add(name, QpdfPageLabels.Of(json.RootElement));
        }

        return labeled;
    }
}
