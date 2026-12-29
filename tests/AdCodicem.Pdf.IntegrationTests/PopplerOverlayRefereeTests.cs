using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// A page of another document under or over the pages of a real one, put to poppler and to qpdf (M09, slice 6): <c>pdftotext</c> finds
/// the words of both on each page, and <c>qpdf --check</c> nothing to say.
/// </summary>
[Collection(RefereeCollection.Name)]
public class PopplerOverlayRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    [Theory]
    [MemberData(nameof(OverlaidOutput.Cases), MemberType = typeof(OverlaidOutput))]
    public async Task A_page_says_its_words_and_those_of_the_page_drawn_on_it(string file, string from, int index, bool under)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var own = await WordsAsync(file);
        var brought = (await WordsAsync(from))[index];

        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            var path = OverlaidOutput.Write(output, file, from, index, under, $"overlay-poppler-{mode}", mode);

            var after = await WordsAsync(path);
            var (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--check", referee.Map(path));

            exitCode.Should().Be(0, stdout + stderr);
            after.Should().HaveSameCount(own);

            for (var page = 0; page < own.Length; page++)
            {
                after[page].Should().BeEquivalentTo([.. own[page], .. brought]);
            }
        }
    }

    /// <summary>Gives the words of each page, in the order of its content.</summary>
    private async Task<string[][]> WordsAsync(string path)
    {
        var (exitCode, text, stderr) = await referee.RunAsync("pdftotext", "-raw", "-enc", "UTF-8", referee.Map(path), "-");
        exitCode.Should().Be(0, stderr);

        // Each page ends in a form feed.
        return [.. text.Split('\f')[..^1].Select(page => page.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))];
    }
}
