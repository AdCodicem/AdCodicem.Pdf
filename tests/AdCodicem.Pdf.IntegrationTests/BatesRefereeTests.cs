using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>M09's Bates set held to poppler and qpdf: the numbers <c>pdftotext</c> reads run without a gap across it, and qpdf labels each page with its own.</summary>
[Collection(RefereeCollection.Name)]
public class BatesRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task Pdftotext_reads_the_numbers_one_after_the_other_and_qpdf_labels_the_pages_with_them()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var said = new List<string>();
        var labels = new List<string>();
        var paths = new List<string>();
        var map = BatesSet.Write((file, document) =>
        {
            paths.Add(output.PathOf($"bates-{Path.GetFileName(file)}"));
            _ = document.Save(paths[^1]);
        });

        foreach (var path in paths)
        {
            var (exitCode, text, stderr) = await referee.RunAsync("pdftotext", "-raw", "-enc", "UTF-8", referee.Map(path), "-");
            exitCode.Should().Be(0, stderr);

            // Each page ends in a form feed; a page that says two numbers, or none, breaks the run.
            said.AddRange(text.Split('\f')[..^1].Select(static page => string.Join(' ', page.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Where(static word => word.StartsWith("ABC0", StringComparison.Ordinal)))));

            var (_, json, _) = await referee.RunAsync("qpdf", "--json=2", "--json-key=pages", referee.Map(path));
            using var pages = JsonDocument.Parse(json);
            labels.AddRange(pages.RootElement.GetProperty("pages").EnumerateArray().Select(static page => LabelOf(page.GetProperty("label"))));
        }

        var expected = map.Entries.SelectMany(static entry => Enumerable.Range(0, entry.Range.Count).Select(page => entry.Range.TextOf(Documents.PdfBatesNumber.Create(entry.Range.First.Value + page)))).ToArray();
        expected.Should().StartWith("ABC000001").And.OnlyHaveUniqueItems();
        said.Should().Equal(expected);
        labels.Should().Equal(expected);
    }

    /// <summary>Gives a page's label as qpdf's dictionary for that page alone says it, a decimal one after its prefix.</summary>
    private static string LabelOf(JsonElement label)
    {
        label.GetProperty("/S").GetString().Should().Be("/D");
        return $"{label.GetProperty("/P").GetString()!["u:".Length..]}{label.GetProperty("/St").GetInt64()}";
    }
}
