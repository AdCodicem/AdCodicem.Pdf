using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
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

        // What stays at one place of each page is at the bottom of each, under the rest of it.
        string[] footer = [];
        if (body.QuerySelector("footer") is { } element)
        {
            footer = Words(element.TextContent);
            element.Remove();
        }

        var written = Words(body.TextContent);
        var (poppler, repairs) = await new PopplerReferee(referee).TextAsync(path);
        repairs.Should().BeEmpty();
        WordsOverFooters(poppler!).Should().Equal(written);

        var (exitCode, mupdf, errors) = await referee.RunAsync("mutool", "draw", "-F", "txt", referee.Map(path));
        exitCode.Should().Be(0, errors);
        WordsOverFooters(mupdf).Should().Equal(written);

        string[] WordsOverFooters(string text)
        {
            var pages = text.TrimEnd('\n', '\f').Split('\f').Select(Words).ToList();
            pages.Should().AllSatisfy(page => page.TakeLast(footer.Length).Should().Equal(footer));

            return [.. pages.SelectMany(page => page.SkipLast(footer.Length))];
        }
    }

    /// <summary>
    /// The address of a letter is read through the window of its envelope: wherever its style puts it from, MuPDF finds its lines within a tenth of a millimeter of
    /// the place declared, 110 mm from the left of the sheet and 50 mm from its top.
    /// </summary>
    [Theory]
    [InlineData("<div class='address' style='position: absolute; left: 90mm; top: 30mm'>")]
    [InlineData("<div style='position: relative; left: 2cm; top: 1cm'><div class='address' style='position: absolute; left: 70mm; top: calc(20mm - 18pt)'>")]
    [InlineData("<div class='address' style='position: fixed; right: 0; top: 30mm'>")]
    [InlineData("<div class='address' style='float: right; margin-top: calc(30mm - 18pt)'>")]
    public async Task An_address_is_in_the_window_of_its_envelope(string open)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const double PerMillimeter = 72 / 25.4;
        var path = output.PathOf($"html-window-{open.Length}.pdf");
        var html = $$"""
            <!doctype html><style>
            @page { size: A4; margin: 20mm }
            body { margin: 0; font: 12pt/18pt serif }
            p { margin: 0 }
            .address { width: 80mm; height: 30mm }
            </style><p>Sender</p>{{open}}<p>Ms Example</p><p>12 Sample Street</p><p>75000 Paris</p></div></div><p style='clear: both'>Dear customer,</p>
            """;

        await using (var stream = File.Create(path))
        {
            _ = await new PdfRenderer().RenderAsync(HtmlSource.FromText(html), stream, cancellationToken: TestContext.Current.CancellationToken);
        }

        var (exitCode, text, errors) = await referee.RunAsync("mutool", "draw", "-F", "stext", referee.Map(path));
        exitCode.Should().Be(0, errors);
        var lines = XDocument.Parse(text).Descendants("line").ToDictionary(
            static line => string.Concat(line.Descendants("char").Select(static character => (string)character.Attribute("c")!)),
            static line => (Left: OriginOf(line, "x"), Baseline: OriginOf(line, "y")),
            StringComparer.Ordinal);

        // The first line of the page is 20 mm from the top of the sheet, which its margin says: how far under that the font has its baseline is the same for the others.
        var margin = lines["Sender"].Baseline - (20 * PerMillimeter);
        string[] address = ["Ms Example", "12 Sample Street", "75000 Paris"];
        foreach (var (index, line) in address.Index())
        {
            (lines[line].Left / PerMillimeter).Should().BeApproximately(110, 0.1, line);
            ((lines[line].Baseline - margin - (index * 18)) / PerMillimeter).Should().BeApproximately(50, 0.1, line);
        }

        static double OriginOf(XElement line, string axis) => double.Parse((string)line.Descendants("char").First().Attribute(axis)!, CultureInfo.InvariantCulture);
    }

    /// <summary>Gives the words of a text, broken at the spaces HTML breaks a line at.</summary>
    private static string[] Words(string text) => BreakingSpaces().Split(text.Trim(' ', '\t', '\n', '\f', '\r'));

    [GeneratedRegex("</(?:div|h[1-6]|li|p|td|th)>|<br>")]
    private static partial Regex BlockEnds();

    [GeneratedRegex("[ \\t\\n\\f\\r]+")]
    private static partial Regex BreakingSpaces();
}
