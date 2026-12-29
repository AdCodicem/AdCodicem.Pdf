using System.Text.Json;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// A letterhead under real invoices, and a page of a report over one, put to PyMuPDF (M09, slice 6): MuPDF draws the text of the
/// page under first, the document's own next and that of the page over last, all of each.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class CorpusOverlayTests(PythonRefereeContainer referee, RefereeOutput output)
{
    [Theory]
    [MemberData(nameof(OverlaidOutput.Cases), MemberType = typeof(OverlaidOutput))]
    public async Task Underlays_are_drawn_first_and_overlays_last(string file, string from, int index, bool under)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            var path = OverlaidOutput.Write(output, file, from, index, under, $"overlay-pymupdf-{mode}", mode);

            var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pymupdf_referee.py", "trace", referee.Map(file), referee.Map(from), referee.Map(path));

            exitCode.Should().Be(0, stderr);
            var drawn = JsonSerializer.Deserialize<string[][]>(stdout)!;
            var brought = drawn[1][index];
            brought.Should().NotBeEmpty();
            drawn[2].Should().Equal(drawn[0].Select(own => under ? brought + own : own + brought));
        }
    }
}
