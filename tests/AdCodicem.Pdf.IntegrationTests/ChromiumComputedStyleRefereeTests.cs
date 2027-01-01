using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Style;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds the styles the HTML engine computes to what Chromium's <c>getComputedStyle()</c> says.</summary>
[Collection(ChromiumRefereeCollection.Name)]
public class ChromiumComputedStyleRefereeTests(ChromiumRefereeContainer referee, RefereeOutput output)
{
    private const string Parent =
        "display: none; font-size: 20px; line-height: 1.5; color: rgb(1, 2, 3); font-weight: 600; text-align: end; position: relative; margin-left: 13px; --p: rgb(9, 9, 9); --l: 77px; --n: 88px";

    private static readonly LonghandProperty[] Longhands = [.. Enumerable.Range(0, PropertyTable.LonghandCount).Select(index => PropertyTable.GetLonghand((PropertyId)index))];

    /// <summary>
    /// Each text of declarations of the set, one at least for each property of the declared level that prints, with values it takes and others it does not.
    /// </summary>
    /// <remarks>
    /// Left out is what has another answer in Chromium 159. It does not have: the properties of generated content, footnotes and bookmarks, <c>font-width</c>,
    /// <c>line-clamp</c>, <c>hyphenate-limit-lines</c>, <c>fit-content()</c> as a size, <c>symbols()</c>, <c>break-before: always</c>, a text as
    /// <c>text-overflow</c>. It has, and the declared level does not: system colors, units of containers, <c>stretch</c>, <c>subgrid</c>, 3D transforms,
    /// <c>display: ruby</c> and <c>math</c>. It writes otherwise: transforms and <c>content</c> of what is not displayed, lists of backgrounds cut to
    /// how many images there are, <c>paint-order</c>, <c>abs(-5%)</c>. It takes a CSS-wide keyword in the name of a font, which CSS Fonts 4, section
    /// 2.1.1 refuses, and system fonts and <c>1ex</c> are its machine's.
    /// </remarks>
    [Fact]
    public async Task Declarations_compute_as_chromium_computes_them()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var registrations = Read("values.css");
        var html = $"<!doctype html><style>{registrations}</style><div style=\"{Parent}\"><span id=\"subject\"></span></div>";
        var question = new ChromiumComputation(html, Read("values.txt").TrimEnd('\n').Split('\n'), [.. Longhands.Select(property => property.Name)]);
        var answers = (await new ChromiumReferee(referee, output).ComputeAsync([question]))[0];
        var differences = question.Declarations.Zip(answers).SelectMany(pair => Differences(registrations, pair.First, pair.Second)).ToList();

        differences.Should().BeEmpty();
    }

    /// <summary>Gives, for each property the engine and Chromium differ on, what each says.</summary>
    private static IEnumerable<string> Differences(string registrations, string declarations, Dictionary<string, string>? answer)
    {
        var bench = new StyleBench(registrations);
        var parent = bench.Resolve(Parent, bench.Resolve(""));
        var initial = bench.Resolve("", parent);
        var read = bench.Read(declarations);

        if (read.Count == 0 != answer is null)
        {
            yield return $"{declarations}\t{(answer is null ? "refused by Chromium" : "refused here")}";
        }

        if (read.Count == 0 || answer is null)
        {
            yield break;
        }

        var ours = bench.Resolve(declarations, parent);

        foreach (var property in Longhands)
        {
            if (answer.TryGetValue(property.Name, out var text)
                ? !ComputedValues.AreSame(bench, property, ours, parent, text)
                : !ComputedValues.AreSame(property, ours, initial))
            {
                yield return $"{declarations}\t{property.Name}\t{ours[property.Id]} here, {text ?? "as before"} in Chromium";
            }
        }
    }

    private static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Referees", "chromium", name));
}
