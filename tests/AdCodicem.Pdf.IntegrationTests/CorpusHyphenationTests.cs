using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Tests.Text.Lines;
using AdCodicem.Pdf.Hyphenation;
using AdCodicem.Pdf.Hyphenation.Patterns;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The contract of the corpus in a column half as wide, its words cut at the end of lines: it is read whole, and cut where Pyphen cuts.</summary>
[Collection(PythonRefereeCollection.Name)]
public class CorpusHyphenationTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private const char SoftHyphen = '\u00AD';

    private const string Read = "import pymupdf, sys; sys.stdout.reconfigure(encoding='utf-8'); print(pymupdf.open(sys.argv[1])[0].get_text())";

    private const string Narrow = "<style>h1, h2 { display: block } body { margin: 0; width: 85mm; hyphens: auto }</style></head>";

    [Fact]
    public async Task Hyphenated_text_extracts_whole()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var (source, page) = LayOut();
        var path = output.PathOf("hyphenated-contract.pdf");
        await File.WriteAllBytesAsync(path, BidiPages.Draw(page.Height.Pixels, [page]), TestContext.Current.CancellationToken);

        var (exitCode, poppler, errors) = await referee.RunAsync("pdftotext", "-raw", referee.Map(path), "-");
        (exitCode, errors).Should().Be((0, string.Empty));
        Whole(poppler).Should().Be(source);

        (exitCode, var mupdf, errors) = await referee.RunAsync(PythonRefereeContainer.Python, "-I", "-c", Read, referee.Map(path));
        exitCode.Should().Be(0, errors);
        Whole(mupdf).Should().Be(source);
    }

    [Fact]
    public async Task Words_are_cut_at_the_places_pyphen_has()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var french = HyphenationLanguages.Shipped.Single(static language => language.Language == "fr");
        var (patterns, listed) = (output.PathOf("contract.tex"), output.PathOf("contract-words.txt"));
        var cuts = CutsIn(LayOut().Page);
        File.Copy(HyphenationWords.PathOf(french.File), patterns, overwrite: true);
        await File.WriteAllLinesAsync(listed, cuts.Select(static cut => cut.Before + cut.After), TestContext.Current.CancellationToken);

        var (exitCode, answer, errors) = await referee.RunScriptAsync(
            "pyphen_referee.py",
            referee.Map(patterns),
            french.MinimumBefore.ToString(CultureInfo.InvariantCulture),
            french.MinimumAfter.ToString(CultureInfo.InvariantCulture),
            referee.Map(listed));

        exitCode.Should().Be(0, errors);
        cuts.Count.Should().BeGreaterThan(5);
        cuts.Zip(JsonSerializer.Deserialize<int[][]>(answer)!).Where(static one => !one.Second.Contains(one.First.Before.Length)).Should().BeEmpty();
    }

    /// <summary>Gives what the contract says, and it laid out.</summary>
    private static (string Source, Fragment Page) LayOut()
    {
        // The text of an element has nothing where a line ends, or a block.
        var document = LayoutBench.Parse(File.ReadAllText(Path.Combine(Corpus.Root, "sources", "contract-fr.html"))
            .Replace("</head>", Narrow, StringComparison.Ordinal)
            .Replace("<br>", "<br> ", StringComparison.Ordinal)
            .Replace("</div>", "</div> ", StringComparison.Ordinal));
        using var bench = new LineBench(hyphenator: new PdfHyphenator());
        var page = bench.Boxes.LayOut(new LayoutBench().Build(document)!, LayoutBench.Page).Fragment;
        bench.Findings.Should().BeEmpty();

        return (Whole(document.QuerySelector("body")!.TextContent), page);
    }

    /// <summary>Gives the words that the end of a line cuts.</summary>
    private static List<(string Before, string After)> CutsIn(Fragment page)
    {
        var cuts = new List<(string, string)>();
        var before = string.Empty;
        Visit(page);

        return cuts;

        void Visit(Fragment fragment)
        {
            if (fragment is not LineFragment)
            {
                foreach (var child in fragment.Children)
                {
                    Visit(child.Fragment);
                }

                return;
            }

            var text = LineBench.TextOf(fragment);

            if (before.Length > 0)
            {
                cuts.Add((before, new string([.. text.TakeWhile(IsOfWord)])));
            }

            static bool IsOfWord(char letter) => char.IsLetter(letter) || letter == '\'';

            before = text[^1] == SoftHyphen ? new string([.. text[..^1].Reverse().TakeWhile(IsOfWord).Reverse()]) : string.Empty;
        }
    }

    /// <summary>Gives a text with one space for any white space, and the words that the end of a line cut whole again: a hyphen that was written for that and is no soft one stays.</summary>
    private static string Whole(string text) =>
        string.Join(' ', text.Replace("\u00AD\n", string.Empty, StringComparison.Ordinal).Replace("-\n", "-", StringComparison.Ordinal).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
