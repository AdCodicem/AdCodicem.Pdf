using AdCodicem.Pdf.Html.Tests.Layout;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds what the pages of a document show of it in their margins to what WeasyPrint shows there.</summary>
[Collection(WeasyPrintRefereeCollection.Name)]
public class WeasyPrintRefereeTests(WeasyPrintRefereeContainer referee, RefereeOutput output)
{
    /// <summary>
    /// The paged report of the corpus is what its source makes: each page has, in its margins, what the referee puts there. So what the engine is held to, the
    /// file or the referee, is one thing.
    /// </summary>
    [Fact]
    public async Task The_paged_report_of_the_corpus_has_the_margins_its_source_makes()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var weasyprint = new WeasyPrintReferee(referee, output);
        var source = await File.ReadAllTextAsync(Path.Combine(Corpus.Root, "sources", "paged-report-fr.html"), TestContext.Current.CancellationToken);
        var document = Corpus.Documents.Single(one => one.File == "documents/report/weasyprint-paged-report-fr.pdf");

        var margins = (await weasyprint.MarginsAsync(source)).Single();
        var pages = await weasyprint.PagesOfAsync(document);

        pages.Should().HaveSameCount(margins);
        pages.Zip(margins)
            .SelectMany((pair, index) => pair.Second.Where(box => !Joined(pair.First).Contains(Joined(box.Value), StringComparison.Ordinal)).Select(box => $"page {index + 1}: {box}"))
            .Should().BeEmpty();
        margins.Select(page => page.GetValueOrDefault("bottom-right")).Should().Equal(Enumerable.Range(1, 15).Select(number => $"page {number} sur 15"));
    }

    /// <summary>Named strings under each policy, running elements and counters are on each page what the referee has there (CSS GCPM 3, section 1).</summary>
    [Fact]
    public async Task What_the_document_gives_to_the_margins_of_each_page_is_what_WeasyPrint_has_there()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        (string Name, string Declarations)[] boxes =
        [
            ("top-left", "content: string(s, start)"),
            ("top-center", "content: string(s)"),
            ("top-right", "content: string(s, last)"),
            ("bottom-left", "content: string(s, first-except)"),
            ("bottom-center", "content: element(h)"),
            ("bottom-right", "content: element(h, last)"),
            ("left-middle", "content: counter(page, upper-roman) '/' counter(c)"),
        ];
        // Left out, where the two differ and the specification has it as here: a counter that goes up in a margin box goes on from page to page (CSS Paged Media 3, section 6.1);
        // and a string set within a running element is set, as it is in any element (CSS GCPM 3, section 1.1.1).
        const string next = "<div style='break-before: page'>x</div>";
        string[] bodies =
        [
            "<div style='string-set: s content()'>A</div><div style='string-set: s content()'>B</div>" + next + next,
            $"<div>x</div><div style='string-set: s content()'>A</div>{next}<div style='string-set: s content()'>B</div>{next}",
            $"<div style='string-set: s content()'>A</div><section style='break-before: page'><div style='string-set: s content()'>B</div></section>{next}",
            $"<div style='string-set: s \"[\" content() \"] \" attr(title)' title=t> A <b>b</b>  c </div>{next}",
            $"<div style='counter-increment: n 4; string-set: s counter(n, upper-roman) \". \" content()'>A</div>{next}",
            $"<div style='break-after: right; string-set: s content()'>A</div><div style='string-set: s content()'>B</div>{next}",
            $"<div style='position: running(h)'>A</div><div>x</div>{next}<div style='position: running(h)'>B</div><div>x</div><div style='position: running(h)'>C</div><div>x</div>{next}",
            $"<div>x</div>{next}<div>x<span style='position: running(h)'>A</span></div>{next}",
            "<div style='height: 90px'></div><div><div style='string-set: s content()'>A</div></div>",
        ];
        var page = $"<!doctype html><style>@page {{ size: 300px; counter-increment: c 2; margin: 100px; {string.Concat(boxes.Select(box => $"@{box.Name} {{ {box.Declarations} }} "))}}}</style>";
        var documents = bodies.Select(body => $"{page}<body style='margin: 0; line-height: 20px; font-size: 10px; orphans: 1; widows: 1'>{body}").ToArray();

        var expected = (await new WeasyPrintReferee(referee, output).MarginsAsync(documents))
            .Select(pages => string.Join(" | ", pages.Select(margins => string.Join("; ", boxes.Select(box => margins.GetValueOrDefault(box.Name, string.Empty))))));

        bodies.Select(body => new MarginBench { PageOf = _ => "counter-increment: c 2" }.SayAll(body, [.. boxes.Select(box => box.Declarations)]).Replace("<", string.Empty, StringComparison.Ordinal).Replace(">", string.Empty, StringComparison.Ordinal))
            .Should().Equal(expected);
    }

    private static string Joined(string text) => string.Concat(text.Where(character => !char.IsWhiteSpace(character)));
}
