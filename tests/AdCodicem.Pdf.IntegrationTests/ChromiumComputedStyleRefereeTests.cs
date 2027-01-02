using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Style;
using AngleSharp.Dom;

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
    /// Left out is what has another answer in Chromium 153. It does not have: the properties of generated content, footnotes and bookmarks, <c>font-width</c>,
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
        var question = new ChromiumComputation(html, Read("values.txt").TrimEnd('\n').Split('\n'), [.. Longhands.Select(NameOf)]);
        var answers = (await new ChromiumReferee(referee, output).ComputeAsync([question]))[0];
        var differences = question.Declarations.Zip(answers).SelectMany(pair => Differences(registrations, pair.First, pair.Second)).ToList();

        string.Join('\n', differences).Should().BeEmpty();
    }

    /// <summary>The three sources of the corpus the milestone is accepted on have, on paper, the styles Chromium gives every element of them.</summary>
    [Fact]
    public Task Reference_sources_cascade_as_chromium_computes() => CompareAsync(
        ["invoice-fr", "report-fr", "contract-fr"], name => File.ReadAllText(Path.Combine(Corpus.Root, "sources", $"{name}.html")));

    /// <summary>Documents written for a framework have, with its stylesheet, the styles Chromium gives them.</summary>
    [Fact]
    public Task Framework_stylesheets_cascade_as_chromium_computes() => CompareAsync(
        ["bootstrap", "normalize", "tailwind", "tailwind in tailwind"],
        name => name switch
        {
            "bootstrap" => Read(Path.Combine("cascade", "bootstrap.html")).Replace("/* the stylesheet */", Framework("bootstrap/bootstrap.css"), StringComparison.Ordinal),
            "normalize" => $"<!doctype html><style>{Framework("normalize.css/normalize.css")}</style>{File.ReadAllText(Path.Combine(Corpus.Root, "sources", "report-fr.html"))}",

            // The space a gradient goes through is not in the declared level: its colors are, and what they are is what is asked.
            "tailwind in tailwind" => $"<!doctype html><style>{Framework("tailwindcss/nested.css").Replace(" in oklab", string.Empty, StringComparison.Ordinal)}</style>{Framework("tailwindcss/nested.html")}",
            _ => $"<!doctype html><style>{Framework("tailwindcss/invoice.css")}</style>{Framework("tailwindcss/invoice.html")}",
        });

    /// <summary>
    /// Pages that hold what the sources of the corpus do not: layers, whose order importance turns round, and keywords that go back to them; the attributes of
    /// tables and fonts that mail has; a page in quirks mode; the size of code; <c>::before</c> and <c>::after</c>.
    /// </summary>
    [Fact]
    public Task Pages_cascade_as_chromium_computes() => CompareAsync(
        ["layers", "attributes", "quirks", "code", "parts"], name => Read(Path.Combine("cascade", $"{name}.html")));

    /// <summary>The properties Chromium does not have: nothing holds what the engine computes of them but its own tests.</summary>
    private static readonly string[] NotOfChromium =
    [
        "font-synthesis-position", "hyphenate-limit-lines", "footnote-display", "footnote-policy", "size", "page-orientation", "marks", "bleed", "string-set",
        "bookmark-level", "bookmark-label", "bookmark-state",
    ];

    /// <summary>Gives the name Chromium has for a property: two are under an older one.</summary>
    private static string NameOf(LonghandProperty property) => property.Name switch
    {
        "font-width" => "font-stretch",
        "line-clamp" => "-webkit-line-clamp",
        var name => name,
    };

    private async Task CompareAsync(string[] names, Func<string, string> read)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var pages = Array.ConvertAll(names, name => new ChromiumPage(read(name), [.. Longhands.Select(NameOf)]));
        var answers = await new ChromiumReferee(referee, output).CascadeAsync(pages);
        Longhands.Select(NameOf).Except(answers.SelectMany(static answer => answer.Styles).SelectMany(static style => style.Keys))
            .Should().BeEquivalentTo(NotOfChromium);
        var differences = names.Zip(pages, answers).SelectMany(one => Differences(one.First, one.Second.Html, one.Third)).ToList();

        string.Join('\n', differences).Should().BeEmpty();
    }

    /// <summary>Gives, for each property of an element the engine and Chromium differ on, what each says, once for the elements both give the same styles.</summary>
    private static IEnumerable<string> Differences(string name, string html, ChromiumCascade answer)
    {
        var document = new DocumentBench(html);
        var bench = new StyleBench();
        var initial = bench.Resolve("");
        var seen = new HashSet<(ComputedStyle Ours, int Theirs)>();
        answer.Elements.Should().HaveCount(document.Count);

        for (var element = 0; element < document.Count; element++)
        {
            foreach (var (place, part) in new[] { (0, CssPseudoElement.None), (1, CssPseudoElement.Before), (2, CssPseudoElement.After) })
            {
                var (ours, theirs) = (document[element, part], answer.Elements[element][place]);
                var what = $"{name}, {Describe(document.Tree[element].Source)}{(part == CssPseudoElement.None ? "" : $"::{part}")}";

                if (ours is null || theirs is null)
                {
                    if (ours is not null || theirs is not null)
                    {
                        yield return $"{what}\t{(ours is null ? "not there here" : "not there in Chromium")}";
                    }

                    continue;
                }

                if (!seen.Add((ours, theirs.Value)))
                {
                    continue;
                }

                var parent = part != CssPseudoElement.None ? document[element]! : document.Tree[element].Parent is >= 0 and var above ? document[above]! : bench.Resolve("");

                foreach (var property in Longhands)
                {
                    // Nothing of the page is displayed for Chromium to answer. A declaration whose variable holds a color the engine does not read yet is as
                    // unset, whatever an earlier one says.
                    if (!(element == 0 && property.Id == PropertyId.Display)
                        && answer.Styles[theirs.Value].TryGetValue(NameOf(property), out var text)
                        && !IsOfChromium(document.Tree[element].Source.LocalName, property.Id, $"{ours[property.Id]}", text)
                        && !(ComputedValues.IsOfLevel4(text) && $"{ours[property.Id]}" == $"{(property.IsInherited ? parent : initial)[property.Id]}")
                        && !ComputedValues.AreSame(bench, property, ours, parent, ComputedValues.WithColorsOf($"{ours[property.Id]}", text)))
                    {
                        yield return $"{what}\t{property.Name}\t{ours[property.Id]} here, {text} in Chromium";
                    }
                }
            }
        }
    }

    /// <summary>Says whether a difference is one of Chromium with the standards, or of what it writes of a style rather than of the style.</summary>
    private static bool IsOfChromium(string element, PropertyId property, string ours, string theirs) => property switch
    {
        // It gives the font it has for what is no family of its own, and the least size a box that is not displayed comes to.
        PropertyId.FontFamily => ours == "serif" && theirs == "\"Times New Roman\"",
        PropertyId.MinWidth or PropertyId.MinHeight => ours == "auto" && theirs == "0px",

        // It does not say that a list counts its items, nor have match-parent, which an item has (HTML, section 15.3.7).
        PropertyId.CounterReset or PropertyId.CounterSet or PropertyId.CounterIncrement => ours.StartsWith("list-item ", StringComparison.Ordinal) && theirs == "none",
        PropertyId.TextAlign => ours is "left" or "right" && theirs == "start",

        // It gives the text of an attribute, and cuts images to their box, as CSS Overflow 4 begins to say.
        PropertyId.Content => ours.StartsWith("attr(", StringComparison.Ordinal),
        PropertyId.OverflowX or PropertyId.OverflowY => element is "img" or "iframe" or "video" or "canvas" or "object" or "embed" && theirs == "clip",

        // -webkit-box, which the declared level does not have: what it holds is laid out as in a block.
        PropertyId.Display => ours == "block" && theirs == "flow-root",

        // Its own stylesheet keeps the rows that are repeated in one piece.
        PropertyId.BreakInside => element is "thead" or "tfoot" && theirs == "avoid",

        _ => false,
    };

    private static string Describe(IElement element) =>
        $"{element.LocalName}{string.Concat(element.Attributes.Select(attribute => $"[{attribute.Name}={attribute.Value}]"))}";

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
            if (answer.TryGetValue(NameOf(property), out var text)
                ? !ComputedValues.AreSame(bench, property, ours, parent, text)
                : !ComputedValues.AreSame(property, ours, initial))
            {
                yield return $"{declarations}\t{property.Name}\t{ours[property.Id]} here, {text ?? "as before"} in Chromium";
            }
        }
    }

    private static string Framework(string name) => File.ReadAllText(Path.Combine(Corpus.Root, "sources", "third-party", name));

    private static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Referees", "chromium", name));
}
