using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's acceptance on updated documents held to poppler: merged by the assembly service, a document saved over in updates
/// shows its latest revision's text, page by page as pdftotext extracts it, and no line of text only an earlier revision
/// shows. That no object only an earlier revision reaches is copied is the unit suite's
/// <c>CorpusAssemblyTests.Only_the_latest_revision_is_carried</c>.
/// </summary>
[Collection(RefereeCollection.Name)]
public class LatestRevisionRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    private const string Separator = "@@ adcodicem ";

    private const string Script = """
        for file; do
          echo "@@ adcodicem $file"
          pdftotext -enc UTF-8 "$file" - 2> /dev/null
        done
        """;

    /// <summary>The committed document an update removed text from, and the remote one saved nine times over.</summary>
    public static TheoryData<string> Updated => [.. Corpus.PathsWhere(document =>
        document.File is "vendor/us-federal/illustrator-irs-pub1-english.pdf" or "remote/us-states/powerbi-pdfium-acrobat-covid-dashboard-nine-updates.pdf")];

    [Theory]
    [MemberData(nameof(Updated))]
    public async Task Pdftotext_shows_no_text_only_an_earlier_revision_shows(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var options = CorpusOptions.For(Corpus.Get(file));
        var stem = Path.GetFileNameWithoutExtension(file);
        var merged = output.PathOf($"latest-{stem}.pdf");
        var earlier = new List<string>();

        var assembler = new PdfAssembler(new PdfAssemblyOptions { ReaderOptions = options });

        await using (var stream = File.Create(merged))
        {
            _ = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromFile(Corpus.PathOf(file))], cancellationToken: token), stream, cancellationToken: token);
        }

        using (var document = new PdfReader(options).Open(Corpus.PathOf(file), cancellationToken: token))
        {
            var revisions = document.GetRevisions(cancellationToken: token).Revisions;

            for (var i = 0; i < revisions.Count - 1; i++)
            {
                var copy = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"latest-{stem}-revision-{i}.pdf"));

                await using (var stream = File.Create(copy))
                {
                    revisions[i].CopyTo(stream);
                }

                earlier.Add(copy);
            }
        }

        string[] files = [RefereeContainer.PathInContainer(file), referee.Map(merged), .. earlier.Select(referee.Map)];
        var (exitCode, stdout, stderr) = await referee.RunAsync(["sh", "-c", Script, "extract", .. files]);
        exitCode.Should().Be(0, stderr);
        var texts = Texts(stdout);
        texts.Should().HaveCount(files.Length);

        var latest = Lines(texts[0]);
        var removed = new HashSet<string>(StringComparer.Ordinal);

        foreach (var text in texts.Skip(2))
        {
            removed.UnionWith(Lines(text));
        }

        removed.ExceptWith(latest);
        texts[1].Should().Be(texts[0], $"{file}: merged, it shows its latest revision's text");
        Lines(texts[1]).Should().NotIntersectWith(removed, $"{file}: no line only an earlier revision shows comes back");
    }

    /// <summary>The text of each file the script extracted, in order.</summary>
    private static List<string> Texts(string stdout)
    {
        var texts = new List<string>();

        foreach (var block in stdout.Split(Separator, StringSplitOptions.None).Skip(1))
        {
            texts.Add(block[(block.IndexOf('\n', StringComparison.Ordinal) + 1)..]);
        }

        return texts;
    }

    /// <summary>The lines of <paramref name="text"/> that hold more than blanks, trimmed.</summary>
    private static HashSet<string> Lines(string text) =>
        [.. text.Split(['\n', '\f'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
}
