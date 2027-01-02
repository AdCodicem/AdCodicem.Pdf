using System.Text.RegularExpressions;
using AdCodicem.Pdf.Html;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M12's first slice: the text of real HTML documents, rendered as PDF, passes <c>qpdf --check</c>, and poppler and MuPDF, two engines that share nothing,
/// extract it whole, in its order, to the last accent.
/// </summary>
[Collection(RefereeCollection.Name)]
public partial class HtmlTextRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    [Theory]
    [InlineData("contract-fr.html")]
    [InlineData("invoice-fr.html")]
    public async Task The_text_of_a_document_extracts_as_it_was_written(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var source = Path.Combine(Corpus.Root, "sources", file);
        var path = output.PathOf($"html-text-{file}.pdf");

        await using (var stream = File.Create(path))
        {
            _ = await new PdfRenderer().RenderAsync(HtmlSource.FromFile(source), stream, cancellationToken: TestContext.Current.CancellationToken);
        }

        var (check, stdout, stderr) = await referee.RunAsync("qpdf", "--check", referee.Map(path));
        (check, stderr).Should().Be((0, string.Empty), stdout);

        // The parser is the engine's own, which reads what a browser does: what is held here is what becomes of the text once read. What ends a block ends a word.
        var html = BlockEnds().Replace(await File.ReadAllTextAsync(source, TestContext.Current.CancellationToken), "$0 ");
        var body = new HtmlParser().ParseDocument(html).Body!;

        // The one text that a stylesheet of these documents has in capitals, which is what is drawn and extracts.
        foreach (var title in body.QuerySelectorAll(".party h2"))
        {
            title.TextContent = title.TextContent.ToUpperInvariant();
        }

        var written = body.TextContent;
        var (poppler, repairs) = await new PopplerReferee(referee).TextAsync(path);
        repairs.Should().BeEmpty();
        Words(poppler!).Should().Equal(Words(written));

        var (exitCode, mupdf, errors) = await referee.RunAsync("mutool", "draw", "-F", "txt", referee.Map(path));
        exitCode.Should().Be(0, errors);
        Words(mupdf).Should().Equal(Words(written));
    }

    /// <summary>Gives the words of a text, broken at the spaces HTML breaks a line at.</summary>
    private static string[] Words(string text) => BreakingSpaces().Split(text.Trim(' ', '\t', '\n', '\f', '\r'));

    [GeneratedRegex("</(?:div|h[1-6]|li|p|td|th)>|<br>")]
    private static partial Regex BlockEnds();

    [GeneratedRegex("[ \\t\\n\\f\\r]+")]
    private static partial Regex BreakingSpaces();
}
