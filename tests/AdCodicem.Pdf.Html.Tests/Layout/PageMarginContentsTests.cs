using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>What the margins of each page hold: the named strings and the running elements of the document (CSS GCPM 3, section 1), the counters of the pages (CSS Paged Media 3, section 6), and quotes.</summary>
public sealed class PageMarginContentsTests
{
    private const string Four = "content: string(s, start) ',' string(s) ',' string(s, last) ',' string(s, first-except)";

    /// <summary>The start, the first, the last, and the first but on a page that has one (section 1.1.2).</summary>
    [Theory]
    [InlineData("<p>x</p>", ",,,")]
    [InlineData("<div style='string-set: s content()'>A</div>", "A,A,A,")]
    [InlineData("<div>x</div><div style='string-set: s content()'>A</div>", ",A,A,")]
    [InlineData("<div style='string-set: s content()'>A</div><div style='string-set: s content()'>B</div><div style='break-before: page'>x</div>", "A,A,B, | B,B,B,B")]
    [InlineData("<div style='string-set: s content()'>A</div><div style='break-before: page'>x</div><div style='string-set: s content()'>B</div>", "A,A,A, | A,B,B,")]
    [InlineData("<div style='string-set: s content()'>A</div><section style='break-before: page'><div style='string-set: s content()'>B</div></section>", "A,A,A, | B,B,B,")]
    [InlineData("<div style='string-set: s content()'>A</div><div style='break-before: page'>x</div><div style='break-before: page'>x</div>", "A,A,A, | A,A,A,A | A,A,A,A")]
    [InlineData("<div style='string-set: s content()'>A</div><div style='break-before: left'>x</div><div style='break-before: left; string-set: s content()'>B</div>", "A,A,A, | A,A,A,A | A,A,A,A | B,B,B,")]
    [InlineData("<div style='position: absolute'>x</div><div style='string-set: s content()'>A</div>", "A,A,A,")]
    [InlineData("<ul style='margin: 0'><li><div style='string-set: s content()'>A</div></ul>", "A,A,A,")]
    public void A_named_string_has_the_value_of_each_page(string body, string pages) => MarginBench.Say(body, Four).Should().Be(pages);

    /// <summary>It is on the page of the element that gives it, wherever that one goes at last.</summary>
    [Theory]
    [InlineData("<div style='height: 90px'></div><div style='string-set: s content()'>A</div>", ",,, | A,A,A,")]
    [InlineData("<div style='height: 60px'></div><div style='break-inside: avoid'><div style='string-set: s content()'>A</div><div style='height: 30px'></div></div>", ",,, | A,A,A,")]
    [InlineData("<div style='height: 60px'></div><div style='string-set: s content(); break-after: avoid'>A</div><div style='height: 30px; break-inside: avoid'></div>", ",,, | A,A,A,")]
    [InlineData("<div style='height: 80px'></div><div style='string-set: s content(); break-after: avoid'>A</div><img style='height: 30px; display: block'>", ",,, | A,A,A,")]
    [InlineData("<div style='white-space: pre'>1\n2\n3\n4\n5\n<span style='string-set: s content()'>A</span>\n7</div>", ",,, | A,A,A,")]
    [InlineData("<div style='white-space: pre'>1\n2\n3\n4\n<b style='string-set: s content()'>A</b>\n<b style='string-set: s content()'>B</b>\n7\n8\n9\n10\n<b style='string-set: s content()'>C</b></div>", ",A,A, | B,B,B, | C,C,C,")]
    [InlineData("<div style='white-space: pre'>1\n2\n3\n4\n5\n6<span style='string-set: s \"A\"'></span></div>", ",,, | ,A,A,")]
    [InlineData("<div><span style='string-set: s \"A\"'></span></div>", "A,A,A,")]
    [InlineData("<div style='white-space: pre'>1\n2\n3\n4\n5\n<i style='display: inline-block; string-set: s content()'>A</i></div>", ",,, | A,A,A,")]
    [InlineData("<div style='overflow: auto; height: 220px'><div style='height: 90px'></div><div style='string-set: s content()'>A</div><div style='height: 90px'></div><div style='string-set: s content()'>B</div></div>", ",A,A, | A,A,A,A | A,B,B,")]
    [InlineData("<div style='overflow: auto; height: 220px'><div style='height: 220px'></div><div style='string-set: s \"A\"'></div></div>", ",,, | ,,, | ,A,A,")]
    [InlineData("<div style='position: fixed'><div style='string-set: s content()'>A</div></div><div style='height: 150px'></div>", "A,A,A, | A,A,A,A")]
    [InlineData("<div style='height: 60px'></div><div style='white-space: pre'>1\n2<b style='string-set: s \"A\"'></b><div style='break-before: page'>x</div></div>", ",A,A, | A,A,A,A")]
    [InlineData("<ul style='margin: 0'><li>x <b style='string-set: s content()'>A</b></ul>", ",A,A,")]
    [InlineData("<ul style='margin: 0'><li><b style='string-set: s content()'>A</b></ul>", "A,A,A,")]
    [InlineData("<div><b style='string-set: s \"A\"'><i style='display: inline-block; height: 150px'></i></b><br><b style='string-set: s \"B\"'>x</b></div>", "A,A,A, | A,B,B,")]
    [InlineData("<div>x <b style='string-set: s \"A\"'></b></div>", ",A,A,")]
    [InlineData("<div style='height: 90px'></div><h1 style='display: inline-block; string-set: s content()'>A</h1><div>x</div><h1 style='display: inline-block; string-set: s content()'>B</h1>", ",,, | A,A,B,")]
    [InlineData("<div style='break-after: page'>x</div><img alt=A style='display: block; string-set: s attr(alt)'>", ",,, | A,A,A,")]
    [InlineData("<div style='break-after: page'>x</div><img alt=A style='string-set: s attr(alt)'>", ",,, | A,A,A,")]
    [InlineData("<div style='break-after: page'>x</div><section title=A style='display: contents; string-set: s attr(title)'><div style='string-set: s \"B\"'>x</div></section>", ",,, | A,A,B,")]
    [InlineData("<div style='break-after: page'>x</div><section title=A style='display: contents; string-set: s attr(title)'>x</section>", ",,, | A,A,A,")]
    [InlineData("<div style='break-after: page'>x</div><section title=A style='display: contents; string-set: s attr(title)'>x<div>x</div></section>", ",,, | A,A,A,")]
    [InlineData("<div>x</div><section style='display: contents; string-set: s \"A\"'></section>", ",A,A,")]
    [InlineData("<section style='display: contents; string-set: s \"A\"'><i style='display: none; string-set: s \"B\"'></i><div>x</div></section>", "A,A,B,")]
    [InlineData("<div style='position: fixed'><img alt=A style='string-set: s attr(alt)'></div><div>x</div>", "A,A,A,")]
    [InlineData("<div style='height: 90px'></div><div style='float: left'><b style='string-set: s \"A\"'>x</b></div><div>x</div>", ",,, | A,A,A,")]
    [InlineData("<div>x</div><div style='float: left; string-set: s \"A\"'>x</div><div style='break-before: page'>x</div>", ",,, | A,A,A,")]
    [InlineData("<div style='white-space: pre'>1\n2\n3\n4\n5\n<i style='float: left; string-set: s \"A\"'>x</i>6</div>", ",,, | A,A,A,")]
    [InlineData("<div><i style='float: left; string-set: s \"A\"'>x</i></div><div style='break-before: page'>x</div>", "A,A,A, | A,A,A,A")]
    [InlineData("<table style='border-spacing: 0'><tr><td style='padding: 0'><div style='height: 150px'></div><div style='string-set: s \"A\"'>x</div><td style='padding: 0'><div style='string-set: s \"B\"'>x</div></table>", ",B,B, | B,A,A,")]
    [InlineData("<table style='border-spacing: 0'><tr><td rowspan=2 style='vertical-align: bottom; padding: 0'><div style='string-set: s \"A\"'>x</div><td style='padding: 0'><div style='height: 70px; string-set: s \"B\"'>x</div><tr><td style='padding: 0'><div style='height: 70px; string-set: s \"C\"'>x</div></table>", ",B,C, | A,A,A,")]
    [InlineData("<table style='border-spacing: 0'><tr><td style='padding: 0'><div style='height: 50px'></div><div style='height: 90px; string-set: s \"A\"'>x</div><td style='padding: 0'><div style='string-set: s \"B\"'>x</div></table>", ",A,B, | B,B,B,B")]
    public void An_element_gives_its_string_on_the_page_it_is_on(string body, string pages) => MarginBench.Say(body, Four).Should().Be(pages);

    /// <summary>The text, the parts beside it, attributes, counters and strings (section 1.1.1).</summary>
    [Theory]
    [InlineData("<div style='string-set: s content()'> A \n <b>b</b>  c </div>", "A b c")]
    [InlineData("<div style='string-set: s content(text)'>A<br>b<i>c</i><p>d</p></div>", "A bcd")]
    [InlineData("<div style='string-set: s \"[\" content() \"]\"' data-before=\"content: '1. '\" data-after=\"content: '!'\">A</div>", "[A]")]
    [InlineData("<div style='string-set: s content(before) content() content(after)' data-before=\"content: '1. '\" data-after=\"content: '!'\">A</div>", "1. A!")]
    [InlineData("<div style='string-set: s content(before) \"-\" content(after)' data-before=\"content: '1'; display: block\">A</div>", "1-")]
    [InlineData("<div style='display: list-item; list-style-type: decimal; counter-reset: list-item 6; string-set: s content(marker) content()'>A</div>", "7. A")]
    [InlineData("<div style='string-set: s content(first-letter)'> «Été»</div>", "«É")]
    [InlineData("<div style='string-set: s content(first-letter)'>A) b</div>", "A)")]
    [InlineData("<div style='string-set: s content(first-letter)' data-before=\"content: '12'\">A</div>", "1")]
    [InlineData("<div style='string-set: s \"-\" content(first-letter)'>...</div>", "-")]
    [InlineData("<div style='string-set: s attr(id) \"/\" attr(title)' id=i>A</div>", "i/")]
    [InlineData("<div style='counter-increment: c 4; string-set: s counter(c, upper-roman) \". \" content()'>A</div>", "IV. A")]
    [InlineData("<div style='string-set: s \"on \" counter(page) \" of \" counter(pages)'>A</div>", "on 1 of N")]
    [InlineData("<div style='string-set: s \"a\", s \"b\"'>A</div>", "a")]
    [InlineData("<div style='display: none; string-set: s content()'>A <b>b</b><p>c</div>", "A bc")]
    [InlineData("<div style='display: contents; string-set: s content()'>A</div>", "A")]
    [InlineData("<img style='string-set: s \"[\" content() attr(alt) \"]\"' alt=A>", "[A]")]
    [InlineData("<div>x<br style='string-set: s \"A\"'>y</div>", "A")]
    [InlineData("<div style='string-set: s content()'>A<div style='string-set: t content()'>b</div>c</div>", "Abc")]
    [InlineData("<div style='string-set: s content(first-letter)'>(A</div>", "(A")]
    [InlineData("<div style='string-set: s content(first-letter)'>A-b</div>", "A")]
    [InlineData("<div style='string-set: s content(first-letter)'>A_ b</div>", "A_")]
    [InlineData("<div style='string-set: s content(before)' data-before=\"content: 'p. ' counter(page) '/' counter(pages)\">A</div>", "p. 1/N")]
    [InlineData("<div style='string-set: s content(first-letter)' data-before=\"content: counter(page)\">A</div>", "A")]
    [InlineData("<div style='display: none; string-set: s content()'>A<!-- x --></div>", "A")]
    [InlineData("<div style='string-set: s content()'>A<span style='display: none; string-set: t content()'>hidden</span>b</div>", "Ab")]
    public void A_string_is_set_to_what_the_element_says(string body, string text) => MarginBench.Say(body, "content: string(s)").Should().Be(text);

    [Fact]
    public void The_head_of_a_document_sets_strings_too()
    {
        var bench = new LayoutBench();
        var root = bench.Build(LayoutBench.Parse("<!doctype html><html><head><title style='string-set: s content()'>The title</title><meta content=me style='string-set: t attr(content)'></head><body>x"))!;
        var margins = bench.MarginContents();
        var page = new PageBench().Paginate(root, cancellationToken: TestContext.Current.CancellationToken).Single();
        var content = margins.Of(page.Root, bench.StyleOf(""), [new(default, bench.StyleOf("content: string(s) ', ' string(t)"))]).Single();

        ((InlineContent)content.Value!).Text.Should().Be("The title, me");
    }

    /// <summary>It is out of the flow, where nothing is left of it, and on the pages from its own on (section 1.2).</summary>
    [Theory]
    [InlineData("<div style='position: running(h)'>A</div><div>x</div>", "<A>; <A>")]
    [InlineData("<div style='position: running(h)'><p>A</p><p>b</p></div><div>x</div>", "<A/b>; <A/b>")]
    [InlineData("<table><tr><td>x<tr><td>y<td><p style='position: running(h)'>A</p></table>", "<A>; <A>")]
    [InlineData("<table><tr><td>x<td>y<span style='position: running(h)'>A</span><tr style='break-before: page'><td rowspan=2>z<td>t<tr><td><b style='position: running(h)'>B</b>", "<A>; <A> | <B>; <B>")]
    [InlineData("<section style='display: table'><div style='display: table-row'><b style='display: table-cell'>x</b><p style='position: running(h)'>A</p></div></section>", "<A>; <A>")]
    [InlineData("<div>x</div>", "; ")]
    [InlineData("<div style='position: running(h)'>A</div><div style='position: running(h)'>B</div><div>x</div><div style='break-before: page'>x</div>", "<A>; <B> | <B>; <B>")]
    [InlineData("<div style='height: 90px'></div><div><div style='position: running(h)'>A</div>x</div>", ";  | <A>; <A>")]
    [InlineData("<div>a<span style='position: running(h)'>A</span>b</div>", "<A>; <A>")]
    [InlineData("<div>x</div><div style='position: running(h)'>A</div><div style='break-before: page'>x</div>", ";  | <A>; <A>")]
    [InlineData("<div>x</div><div style='position: running(h)'>A</div>", "<A>; <A>")]
    [InlineData("<div>x</div><div><div>x</div><div style='position: running(h)'>A</div></div><div style='break-before: page'>x</div>", "<A>; <A> | <A>; <A>")]
    [InlineData("<div style='position: running(h)'>page <b data-before='content: counter(page) \"/\" counter(pages)'></b></div><div>x</div><div style='break-before: page'>x</div>", "<page 1/N>; <page 1/N> | <page 2/N>; <page 2/N>")]
    [InlineData("<div style='position: running(g)'>G<div style='position: running(h)'>A</div></div><div>x</div>", "<A>; <A>")]
    public void A_running_element_is_in_the_margins(string body, string pages) => MarginBench.Say(body, "content: element(h)", "content: element(h, last)").Should().Be(pages);

    [Fact]
    public void A_running_element_takes_no_place_where_it_was() =>
        PageBench.Say("<div id=a>x</div><div id=h style='position: running(h); height: 50px'>A</div><div id=b>x</div>").Should().Be("a 0 20, b 20 20");

    [Fact]
    public void An_image_may_run() => MarginBench.Say("<img style='position: running(h)'><div>x</div>", "content: element(h, start) / 'logo'").Should().Be("<<img>>");

    /// <summary>The counter of the pages goes up by one on each, unless the page says otherwise; the others are those of the pages too.</summary>
    [Theory]
    [InlineData("", "content: counter(page) '/' counter(pages)", "1/N | 2/N | 3/N")]
    [InlineData("counter-increment: page 2", "content: counter(page, lower-roman)", "ii | iv | vi")]
    [InlineData("counter-increment: c", "content: counter(page) counter(c)", "11 | 22 | 33")]
    [InlineData("counter-reset: page 7", "content: counter(page)", "8 | 8 | 8")]
    [InlineData("counter-set: page 7", "content: counter(page)", "7 | 7 | 7")]
    [InlineData("", "content: counter(c); counter-increment: c 3", "3 | 6 | 9")]
    [InlineData("", "content: open-quote 'a' close-quote", "“a” | “a” | “a”")]
    [InlineData("", "content: open-quote", "“ | “ | “")]
    public void Each_page_has_its_counters_and_its_quotes(string page, string box, string pages) =>
        new MarginBench { PageOf = _ => page }.SayAll("<div>x</div><div style='break-before: page'>x</div><div style='break-before: page'>x</div>", box).Should().Be(pages);

    /// <summary>A stylesheet of a line gives each element as many strings as it likes: they are held to what a document may be, and take no more time than that.</summary>
    [Fact]
    public void What_all_the_strings_come_to_is_limited()
    {
        var names = string.Join(',', Enumerable.Range(0, 100_000).Select(index => $"s{index} content()"));
        var bench = new MarginBench(PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapDocumentLength(20_000_000)).Build());
        var sheet = $"<style>div {{ string-set: {names} }}</style>";

        bench.PagesOf(sheet + string.Concat(Enumerable.Repeat("<div>x</div>", 40)), "content: string(s0)").Should().NotBeEmpty();

        bench.Document.Limits.Should().ContainSingle(finding => finding.Code == PdfDiagnosticCode.LimitDocumentLength);
    }

    /// <summary>What has no text is counted for each time it is asked for, in the document and on each page.</summary>
    [Theory]
    [InlineData("content(before)", "'x'")]
    [InlineData("'x'", "string(none)")]
    public void What_is_asked_for_in_vain_is_limited(string set, string shown)
    {
        static string Many(string item) => item.StartsWith('\'') ? item : string.Join(' ', Enumerable.Repeat(item, 20_000));
        var bench = new MarginBench(PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapDocumentLength(100_000)).Build());
        var body = $"<style>div {{ string-set: s {Many(set)}; break-after: page }}</style>" + string.Concat(Enumerable.Repeat("<div>x</div>", 40));

        bench.PagesOf(body, $"content: {Many(shown)}").Should().HaveCount(40);

        bench.Document.Limits.Should().ContainSingle(finding => finding.Code == PdfDiagnosticCode.LimitDocumentLength);
    }

    /// <summary>A name may be as long as a stylesheet, and is read each time it is looked for.</summary>
    [Theory]
    [InlineData("content: string(NAME)", "")]
    [InlineData("content: element(NAME)", "")]
    [InlineData("content: 'x'", "position: running(NAME)")]
    public void A_long_name_counts_each_time_it_is_looked_for(string box, string element)
    {
        var name = new string('n', 1_000_000);
        var bench = new MarginBench(PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapDocumentLength(200_000)).Build());
        var body = $"<style>i {{ display: block; {element.Replace("NAME", name, StringComparison.Ordinal)} }}</style>" + string.Concat(Enumerable.Repeat("<i>x</i><div style='break-after: page'>x</div>", 10));

        bench.PagesOf(body, box.Replace("NAME", name, StringComparison.Ordinal)).Should().HaveCount(10);

        bench.Document.Limits.Should().ContainSingle(finding => finding.Code == PdfDiagnosticCode.LimitDocumentLength);
    }

    [Fact]
    public void A_root_that_is_fixed_keeps_its_strings()
    {
        var root = new LayoutBench().Build(LayoutBench.Parse("<!doctype html><html style='position: fixed; string-set: s \"A\"'><body>x"))!;

        root.Starts.Should().ContainSingle();
    }

    /// <summary>Each page may have all of what runs: what they come to is limited, beside what each has by right.</summary>
    [Fact]
    public void A_running_element_that_holds_a_document_is_on_no_more_pages_than_the_limit_has_room_for()
    {
        var options = PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapDocumentLength(200_000)).Build();
        var bench = new MarginBench(options);
        var body = $"<div style='position: running(h)'>{new string('a', 60_000)}</div>" + string.Concat(Enumerable.Repeat("<div style='break-after: page'>x</div>", 8));
        var pages = bench.PagesOf(body, "content: element(h)").Select(page => page.Length > 2).ToList();

        pages.Should().Equal(true, true, true, false, false, false, false, false);
        bench.Document.Limits.Should().ContainSingle(finding => finding.Code == PdfDiagnosticCode.LimitDocumentLength);
    }

    /// <summary>Elements one in the other, each with the text of all that is in it.</summary>
    [Fact]
    public void What_strings_take_of_the_text_of_elements_is_limited()
    {
        var bench = new MarginBench(PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapDocumentLength(100_000)).Build());
        var open = string.Concat(Enumerable.Repeat("<div style='string-set: s content()'>", 100));

        bench.PagesOf(open + new string('a', 2_000), "content: string(s)").Should().NotBeEmpty();

        bench.Document.Limits.Should().ContainSingle(finding => finding.Code == PdfDiagnosticCode.LimitDocumentLength);
    }

    [Fact]
    public void Pages_without_end_have_their_margins()
    {
        var options = PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapDocumentLength(20_000)).Build();
        var bench = new MarginBench(options);
        var title = new string('a', 1_000);
        var pages = bench.PagesOf($"<div style='string-set: s \"{title}\"'>x</div>" + string.Concat(Enumerable.Repeat("<div style='break-before: page'>x</div>", 99)), "content: string(s)").ToList();

        pages.Should().HaveCount(100).And.OnlyContain(page => page == title);
        bench.Document.Limits.Should().BeEmpty();
    }
}
