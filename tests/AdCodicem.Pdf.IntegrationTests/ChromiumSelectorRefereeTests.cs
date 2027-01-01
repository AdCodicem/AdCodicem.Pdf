using AdCodicem.Pdf.Html;
using AdCodicem.Pdf.Html.Css;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds what the HTML engine's selectors match to what Chromium's <c>querySelectorAll()</c> returns.</summary>
[Collection(ChromiumRefereeCollection.Name)]
public class ChromiumSelectorRefereeTests(ChromiumRefereeContainer referee, RefereeOutput output)
{
    /// <summary>
    /// Every selector of the set is asked of the page made for it and of the three reference sources, each of which is asked its own as well.
    /// </summary>
    /// <remarks>
    /// Left out is where Chromium 159 is not what the specifications say, which the engine follows and <c>CssSelectorMatcherTests</c>
    /// holds: it refuses <c>[a=b s]</c> and a list, a string or a wildcard in <c>:lang()</c>, and does not pass over the script in <c>de-Latn-CH</c> for
    /// <c>:lang(de-CH)</c>; it takes the names of SVG in any case; it has buttons and hidden inputs be <c>:optional</c>; and it takes a
    /// pseudo-element in <c>:nth-child(1 of …)</c>.
    /// </remarks>
    [Fact]
    public async Task Selectors_match_the_elements_chromium_matches()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var questions = Questions();
        var answers = await new ChromiumReferee(referee, output).SelectAsync(questions);

        foreach (var (question, answer) in questions.Zip(answers))
        {
            Differences(question, answer).Should().BeEmpty(question.Name);
        }
    }

    private static List<ChromiumSelection> Questions()
    {
        string[] selectors = [.. Lines("selectors.txt"), .. Lines("invalid.txt"), .. Lines("nested.txt")];
        var questions = new List<ChromiumSelection>
        {
            new("the page of the set", Read("selectors.html"), selectors),
            new("the page in quirks mode", Read("selectors-quirks.html"), Lines("selectors-quirks.txt")),
        };

        foreach (var source in (string[])["invoice-fr.html", "report-fr.html", "contract-fr.html"])
        {
            var html = File.ReadAllText(Path.Combine(Corpus.Root, "sources", source));
            var style = new HtmlParser().ParseDocument(html).QuerySelector("style")!.TextContent;
            using var tree = CssParser.ParseStylesheet(style, new CssSource(source), SilentCssReport.Instance);
            var own = Enumerable.Range(0, tree.Count)
                .Where(node => tree[node].Kind == CssNodeKind.QualifiedRule)
                .Select(node => style[tree.Tokens[tree[node].Start].Start..tree.Tokens[tree[node].ValueEnd].Start]);
            questions.Add(new ChromiumSelection(source, html, [.. selectors, .. own]));
        }

        return questions;
    }

    /// <summary>Gives, for each selector the engine and Chromium differ on, what each says of it.</summary>
    private static List<string> Differences(ChromiumSelection question, IReadOnlyList<int[]?> answers)
    {
        var names = new CssNames();
        var tree = ElementTree.Read(new HtmlParser().ParseDocument(question.Html), names);
        var selectors = new CssSelectors(names);
        var parser = new CssSelectorParser(selectors, new CssNamespaces(), PdfRenderLimits.Default.MaxSelectorDepth, SilentCssReport.Instance);
        var nested = new CssNestedSelectors(parser);
        var differences = new List<string>();

        foreach (var (text, expected) in question.Selectors.Zip(answers))
        {
            CssRuleSelectors? rule = null;

            // The last is nested in those before it.
            foreach (var part in text.Split(" { "))
            {
                rule = new CssRuleSelectors(CssParser.ParseStylesheet(part + "{}", new CssSource(text), SilentCssReport.Instance), node: 0, rule);
            }

            int[]? found = null;

            if (nested.TryRead(rule!, out var read))
            {
                int[] list = [.. selectors.ListAt(read.Selectors)];

                // One of a part of an element matches no element.
                var matcher = new CssSelectorMatcher(tree, selectors, int.MaxValue, SilentCssReport.Instance);
                found = [.. Enumerable.Range(0, tree.Count).Where(element => Array.Exists(list, index => selectors[index].PseudoElement == CssPseudoElement.None && matcher.Matches(index, element)))];
            }

            if (Say(found) != Say(expected))
            {
                differences.Add($"{text}: {Say(found)} here, {Say(expected)} in Chromium");
            }
        }

        return differences;
    }

    private static string Say(int[]? places) => places is null ? "refused" : $"[{string.Join(' ', places)}]";

    private static string[] Lines(string name) => Read(name).TrimEnd('\n').Split('\n');

    private static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Referees", "chromium", name));
}
