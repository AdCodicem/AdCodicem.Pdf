using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Tests;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>What reads as a list of selectors, and how specific each is (Selectors 4, sections 3, 15 and 16).</summary>
public class CssSelectorParserTests
{
    [Theory]
    [InlineData("*", 0, 0, 0)]
    [InlineData("li", 0, 0, 1)]
    [InlineData("ul li", 0, 0, 2)]
    [InlineData("ul ol+li", 0, 0, 3)]
    [InlineData("h1 + *[rel=up]", 0, 1, 1)]
    [InlineData("ul ol li.red", 0, 1, 3)]
    [InlineData("li.red.level", 0, 2, 1)]
    [InlineData("#x34y", 1, 0, 0)]
    [InlineData("#s12:not(foo)", 1, 0, 1)]
    [InlineData(".foo :is(.bar, #baz)", 1, 1, 0)]
    [InlineData(":is(em, #foo)", 1, 0, 0)]
    [InlineData(".qux:where(em, #foo#bar#baz)", 0, 1, 0)]
    [InlineData(":nth-child(even of li, .item)", 0, 2, 0)]
    [InlineData(":nth-last-child(2n of #a)", 1, 1, 0)]
    [InlineData(":not(em, strong#foo)", 1, 0, 1)]
    [InlineData("a:has(> img, .b .c)", 0, 2, 1)]
    [InlineData("p::before", 0, 0, 2)]
    [InlineData("p:before", 0, 0, 2)]
    [InlineData("p::before::marker", 0, 0, 3)]
    [InlineData("p::before:hover", 0, 1, 2)]
    [InlineData("a:hover", 0, 1, 1)]
    [InlineData("li:only-child", 0, 1, 1)]
    [InlineData("li:only-of-type", 0, 1, 1)]
    [InlineData(":lang(fr, en)", 0, 1, 0)]
    [InlineData(":dir(rtl)", 0, 1, 0)]
    [InlineData(":is()", 0, 0, 0)]
    [InlineData(":is(a, ::before)", 0, 0, 1)]
    public void A_selector_is_as_specific_as_what_it_asks(string text, int ids, int classes, int types)
    {
        var bed = new SelectorBed(string.Empty);

        var specificity = bed.Selectors[bed.Parse(text)![0]].Specificity;

        (specificity.Ids, specificity.Classes, specificity.Types).Should().Be((ids, classes, types));
    }

    [Fact]
    public void A_specificity_is_held_rather_than_counted_into_the_next()
    {
        var bed = new SelectorBed(string.Empty);
        var many = new StringBuilder().Insert(0, ".a", 1_100_000).ToString();

        var specificity = bed.Selectors[bed.Parse(many)![0]].Specificity;

        (specificity.Ids, specificity.Classes, specificity.Types).Should().Be((0, (1 << 20) - 1, 0));
        specificity.CompareTo(CssSpecificity.Id).Should().BeNegative();
        CssSpecificity.Class.CompareTo(CssSpecificity.Type).Should().BePositive();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(",")]
    [InlineData("a,")]
    [InlineData(",a")]
    [InlineData("a,,b")]
    [InlineData("> a")]
    [InlineData("a >")]
    [InlineData("a > > b")]
    [InlineData("a + ~ b")]
    [InlineData("a ! b")]
    [InlineData("#1")]
    [InlineData("#")]
    [InlineData(".")]
    [InlineData(". a")]
    [InlineData(".1")]
    [InlineData("a.")]
    [InlineData("a *b c|d")]
    [InlineData(".a*")]
    [InlineData(".a b.c d.e*")]
    [InlineData("1")]
    [InlineData("'a'")]
    [InlineData("a 1")]
    [InlineData("[]")]
    [InlineData("[ ]")]
    [InlineData("[1]")]
    [InlineData("[*]")]
    [InlineData("[a b]")]
    [InlineData("[a=]")]
    [InlineData("[a=1]")]
    [InlineData("[a=b c]")]
    [InlineData("[a=b i j]")]
    [InlineData("[a=b 1]")]
    [InlineData("[a!=b]")]
    [InlineData("[a~b]")]
    [InlineData("[a~ =b]")]
    [InlineData("[a~]")]
    [InlineData("[a,b]")]
    [InlineData("[|]")]
    [InlineData("[|1]")]
    [InlineData("[x|a]")]
    [InlineData("x|a")]
    [InlineData("x|*")]
    [InlineData("|")]
    [InlineData("*|")]
    [InlineData("|.a")]
    [InlineData("a(b)")]
    [InlineData("a:")]
    [InlineData("a: hover")]
    [InlineData("a::")]
    [InlineData("a:: before")]
    [InlineData("a:::before")]
    [InlineData("a:1")]
    [InlineData("::before a")]
    [InlineData("::before > a")]
    [InlineData("::before.a")]
    [InlineData("::before#a")]
    [InlineData("::before[a]")]
    [InlineData(":not()")]
    [InlineData(":not(a,)")]
    [InlineData(":not(::before)")]
    [InlineData(":not(:before)")]
    [InlineData(":has()")]
    [InlineData(":has(a,)")]
    [InlineData(":has(::before)")]
    [InlineData(":has(:has(a))")]
    [InlineData(":has(:not(:has(a)))")]
    [InlineData(":has(> )")]
    [InlineData(":nth-child()")]
    [InlineData(":nth-child(a)")]
    [InlineData(":nth-child(2n of)")]
    [InlineData(":nth-child(2n of a,)")]
    [InlineData(":nth-child(2n off a)")]
    [InlineData(":nth-child(2n a)")]
    [InlineData(":nth-child(2n 'of' a)")]
    [InlineData(":nth-child(2n of ::before)")]
    [InlineData(":nth-of-type(2n of a)")]
    [InlineData(":nth-last-of-type(2n of a)")]
    [InlineData(":lang()")]
    [InlineData(":lang(1)")]
    [InlineData(":lang(fr,)")]
    [InlineData(":lang(fr en)")]
    [InlineData(":lang(*-fr)")]
    [InlineData(":dir()")]
    [InlineData(":dir(1)")]
    [InlineData(":dir(ltr rtl)")]
    [InlineData(":host()")]
    [InlineData(":state()")]
    [InlineData("::part()")]
    [InlineData("::highlight( )")]
    [InlineData(":host( )")]
    [InlineData(":hover()")]
    [InlineData("::selection b")]
    [InlineData("::-webkit-a > b")]
    [InlineData(":not(::part(a))")]
    public void A_list_with_one_that_does_not_read_is_none_and_said(string text)
    {
        var bed = new SelectorBed(string.Empty);

        bed.Parse(text).Should().BeNull();
        bed.Findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.CssSyntaxError);
        bed.Findings.All[0].Severity.Should().Be(PdfDiagnosticSeverity.Information);
    }

    [Theory]
    [InlineData("a || b")]
    [InlineData("a||b")]
    [InlineData(":nth-col(1)")]
    [InlineData(":nth-last-col(1)")]
    [InlineData(":is")]
    [InlineData(":not")]
    [InlineData(":before(a)")]
    [InlineData(":root(a)")]
    [InlineData(":-moz-placeholder")]
    [InlineData("::-moz-placeholder")]
    [InlineData("::-webkit-a(b)")]
    [InlineData("::marker::before")]
    [InlineData("::before::before")]
    [InlineData("::before::marker::marker")]
    [InlineData("::before:is(:hover)")]
    [InlineData("::before:first-child")]
    [InlineData("::before:visited")]
    [InlineData("::before:target")]
    [InlineData("::before:valid")]
    [InlineData("::before::part(a)")]
    [InlineData("::backdrop(a)")]
    [InlineData("::view-transition-group")]
    [InlineData("a, b:not(:valid)")]
    [InlineData("a:not(b:is(:not(:invalid)), c)")]
    [InlineData("a:not(:has(:in-range))")]
    [InlineData("a, :unknown, b")]
    [InlineData(":a-name-longer-than-any-there-is-in-a-selector")]
    [InlineData(":\u212Averflow")]
    public void A_list_with_one_that_is_not_supported_is_none_and_warned_of(string text)
    {
        var bed = new SelectorBed(string.Empty);

        bed.Parse(text).Should().BeNull();
        bed.Findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.CssSelectorUnsupported);
        bed.Findings.All[0].Severity.Should().Be(PdfDiagnosticSeverity.Warning);
    }

    [Theory]
    [InlineData(":host")]
    [InlineData(":host(a)")]
    [InlineData(":host-context(a)")]
    [InlineData("a::part(b)")]
    [InlineData("::slotted(a)")]
    [InlineData(":state(a)")]
    [InlineData(":valid")]
    [InlineData(":invalid")]
    [InlineData(":in-range")]
    [InlineData(":out-of-range")]
    [InlineData("::part(a):hover")]
    [InlineData("::slotted(a)::before")]
    [InlineData("::file-selector-button")]
    [InlineData("::details-content")]
    public void One_that_browsers_read_and_this_engine_does_not_support_is_warned_of_and_leaves_the_rest_of_its_list(string text)
    {
        var bed = new SelectorBed("<p>");

        bed.Ids($"p, {text}").Should().Be("p");
        bed.Findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.CssSelectorUnsupported);
        (bed.Findings.All[0].Severity, bed.Findings.All[0].Line, bed.Findings.All[0].Column).Should()
            .Be((PdfDiagnosticSeverity.Warning, 1, text.IndexOf(':', StringComparison.Ordinal) is var colon && text.Contains("::", StringComparison.Ordinal) ? colon + 6 : colon + 5));
    }

    [Fact]
    public void A_part_not_supported_has_nothing_in_it()
    {
        var bed = new SelectorBed("<p>");

        bed.Parse("p, ::part(a) b").Should().BeNull();
        bed.Findings.All.Select(finding => finding.Code).Should().Equal(PdfDiagnosticCode.CssSelectorUnsupported, PdfDiagnosticCode.CssSyntaxError);
    }

    [Theory]
    [InlineData(":lin\u212A")]
    [InlineData(":\U00010068over")]
    public void A_character_that_is_not_ascii_is_not_taken_for_one(string text) =>
        new SelectorBed("<p>").Parse(text).Should().BeNull();

    [Fact]
    public void Only_lists_within_each_other_are_deep() =>
        new SelectorBed("<p>").Parse(new StringBuilder().Insert(0, ":is(p)", CssSelectorParser.MostNested + 1).ToString()).Should().ContainSingle();

    [Fact]
    public void A_state_not_known_in_a_negation_is_dropped_by_the_list_around_it_alone()
    {
        var bed = new SelectorBed("<p><b></b>");

        bed.Ids(":is(p:not(:is(:valid)), b)").Should().Be("b");
        bed.Ids(":is(p:not(:valid), b:not(:is(:unknown)))").Should().Be("b", "one that is invalid is dropped alone, and the state is forgotten once said");
        bed.Parse("p:not(:valid)").Should().BeNull();
        bed.Ids("p:not(:is(:unknown, b))").Should().Be("p", "the next list read has forgotten it as well");
        bed.Findings.All.Should().HaveCount(5);
    }

    [Theory]
    [InlineData(":hover :active :focus :focus-visible :focus-within :visited :target :target-within :fullscreen :modal :autofill :-webkit-autofill :popover-open :picture-in-picture :user-valid :user-invalid :active-view-transition :-webkit-full-screen")]
    [InlineData("::selection ::backdrop ::target-text ::search-text ::spelling-error ::grammar-error ::highlight(a) ::cue ::cue(b) ::picker(a) ::checkmark ::-webkit-a:horizontal ::-webkit-a::before ::view-transition ::view-transition-group(a) ::-webkit-a")]
    public void What_is_of_a_screen_alone_matches_nothing_and_is_not_reported(string selectors)
    {
        foreach (var selector in selectors.Split(' '))
        {
            var bed = new SelectorBed("<p>");

            bed.Ids($"p, {selector}").Should().Be("p", selector);
            bed.Findings.All.Should().BeEmpty(selector);
        }
    }

    [Theory]
    [InlineData("hover active focus focus-visible focus-within visited target target-within fullscreen modal autofill -webkit-autofill popover-open picture-in-picture user-valid user-invalid active-view-transition -webkit-full-screen")]
    [InlineData("root scope empty first-child last-child first-of-type last-of-type only-child only-of-type")]
    [InlineData("link any-link checked disabled enabled required optional read-write read-only placeholder-shown default indeterminate defined open")]
    public void A_pseudo_class_misspelled_is_none(string names)
    {
        var table = names.Split(' ');

        foreach (var name in table)
        {
            new SelectorBed("<p>").Parse(":" + name).Should().ContainSingle(name);
            Misspelled.Of(name, table).Should().OnlyContain(other => new SelectorBed("<p>").Parse(":" + other) == null, name);
        }
    }

    [Theory]
    [InlineData("before after marker first-line first-letter placeholder footnote-call footnote-marker", "")]
    [InlineData("selection backdrop target-text search-text spelling-error grammar-error cue view-transition checkmark picker-icon scroll-marker scroll-marker-group", "")]
    [InlineData("highlight cue picker scroll-button", "(a)")]
    public void A_pseudo_element_misspelled_is_none(string names, string argument)
    {
        var table = names.Split(' ');

        foreach (var name in table)
        {
            new SelectorBed("<p>").Parse($"::{name}{argument}").Should().ContainSingle(name);
            Misspelled.Of(name, table).Should().OnlyContain(other => new SelectorBed("<p>").Parse($"::{other}{argument}") == null, name);
        }
    }

    [Theory]
    [InlineData("a,b , c", 3)]
    [InlineData(" a ", 1)]
    [InlineData("a/**/.b", 1)]
    [InlineData("a>b+c~d e", 1)]
    [InlineData("*.a#b[c]:hover", 1)]
    [InlineData("[ a = 'b' i ]", 1)]
    [InlineData("[a|=b]", 1)]
    [InlineData("[*|a|=b]", 1)]
    [InlineData("[|a]", 1)]
    [InlineData("[a=b I]", 1)]
    [InlineData("[a='b's]", 1)]
    [InlineData("*|a", 1)]
    [InlineData("|a", 1)]
    [InlineData("*|*", 1)]
    [InlineData("|*", 1)]
    [InlineData("A:HOVER::BEFORE", 1)]
    [InlineData(":n\\6fT(a)", 1)]
    [InlineData("::-webkit-scrollbar-of-a-name-that-is-long", 1)]
    [InlineData("::selection", 1)]
    [InlineData("a::footnote-call, ::footnote-marker, ::placeholder, ::first-letter, ::first-line, ::marker, ::after::marker", 7)]
    [InlineData(":nth-child(2n/**/of a)", 1)]
    [InlineData(":nth-child( -n + 3 )", 1)]
    [InlineData(":dir( auto )", 1)]
    [InlineData(":lang('*-CH', \"\", fr)", 1)]
    [InlineData(":visited, :target, :focus, :focus-within, :focus-visible, :active, :fullscreen, :modal, :target-within", 9)]
    public void A_list_has_a_selector_between_its_commas(string text, int count)
    {
        var bed = new SelectorBed(string.Empty);

        bed.Parse(text).Should().HaveCount(count);
        bed.Findings.All.Should().BeEmpty();
    }

    [Theory]
    [InlineData(":is(a, ::before, b)", 2, 1)]
    [InlineData(":is(a,, b)", 2, 0)]
    [InlineData(":is(a,)", 1, 0)]
    [InlineData(":where(:unknown, 1)", 0, 2)]
    [InlineData(":is(:not(::before), a)", 1, 1)]
    public void Is_and_where_drop_what_does_not_read_and_say_it(string text, int kept, int findings)
    {
        var bed = new SelectorBed(string.Empty);

        var selector = bed.Selectors[bed.Parse(text)!.Single()];

        bed.Selectors.SimplesOf(bed.Selectors.CompoundsOf(selector)[0])[0].ListCount.Should().Be(kept);
        bed.Findings.All.Should().HaveCount(findings);
    }

    [Fact]
    public void A_finding_is_at_the_selector_or_at_the_argument_it_is_of()
    {
        var bed = new SelectorBed(string.Empty);

        bed.Parse("a, b:unknown").Should().BeNull();
        bed.Parse("a\n, :is(b,\n :unknown)").Should().NotBeNull();

        bed.Findings.All.Select(finding => (finding.Line, finding.Column)).Should().Equal((1, 1), (3, 2));
    }

    [Theory]
    [InlineData("::before", CssPseudoElement.Before)]
    [InlineData(":after", CssPseudoElement.After)]
    [InlineData("::before::marker", CssPseudoElement.BeforeMarker)]
    [InlineData(":after::marker", CssPseudoElement.AfterMarker)]
    [InlineData(":first-line", CssPseudoElement.FirstLine)]
    [InlineData(":FIRST-letter", CssPseudoElement.FirstLetter)]
    [InlineData("::placeholder", CssPseudoElement.Placeholder)]
    [InlineData("::marker", CssPseudoElement.Marker)]
    [InlineData("::footnote-call", CssPseudoElement.FootnoteCall)]
    [InlineData("::footnote-marker", CssPseudoElement.FootnoteMarker)]
    [InlineData("a", CssPseudoElement.None)]
    public void A_selector_says_the_part_it_is_of(string text, object part)
    {
        var bed = new SelectorBed(string.Empty);

        bed.Selectors[bed.Parse(text)![0]].PseudoElement.Should().Be((CssPseudoElement)part);
    }

    [Fact]
    public void Selectors_within_each_other_are_read_to_a_depth_and_warned_of_past_it()
    {
        static string Nest(int count) => string.Concat(Enumerable.Repeat(":not(", count)) + "a" + new string(')', count);
        var bed = new SelectorBed(string.Empty);

        bed.Parse(Nest(CssSelectorParser.MostNested)).Should().NotBeNull();
        bed.Findings.All.Should().BeEmpty();
        bed.Parse(Nest(CssSelectorParser.MostNested + 1)).Should().BeNull();
        bed.Parse(Nest(100_000)).Should().BeNull();

        bed.Findings.All.Should().HaveCount(2).And.OnlyContain(finding => finding.Code == PdfDiagnosticCode.CssSelectorUnsupported);
        bed.Parse(Nest(CssSelectorParser.MostNested)).Should().NotBeNull("what was read before counts no more");
    }

    [Theory]
    [InlineData("a,")]
    [InlineData("a ")]
    [InlineData(".a")]
    [InlineData("a>")]
    [InlineData(":is(")]
    [InlineData(":is(a,")]
    [InlineData(":is(:is(a),")]
    [InlineData(":is(::before),")]
    [InlineData("[a]")]
    [InlineData(":lang(a),")]
    [InlineData(":not(:hover)")]
    [InlineData("a|")]
    [InlineData("::before")]
    [InlineData(":nth-child(1 of a)")]
    public void A_list_of_one_piece_repeated_takes_no_more_time_than_its_length(string piece)
    {
        var bed = new SelectorBed(string.Empty);
        var text = new StringBuilder().Insert(0, piece, 1_000_000 / piece.Length).Append('a').ToString();
        text += new string(')', text.Count(character => character == '(') - text.Count(character => character == ')'));
        var used = ThreadCpuTime.Used;

        bed.Parse(text);

        (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void A_prefix_is_of_the_namespace_declared_for_it_and_its_case_counts()
    {
        var bed = new SelectorBed("<p id=p><svg id=s><a id=i></a></svg><a id=h></a>");
        bed.Namespaces.Declare("svg", bed.NumberOf(ElementTree.SvgNamespace));

        bed.Ids("svg|a").Should().Be("i");
        bed.Ids("svg|*").Should().Be("s i");
        bed.Ids("*|a").Should().Be("i h");
        bed.Ids("|a").Should().BeEmpty();
        bed.Ids("a").Should().Be("i h");
        bed.Parse("SVG|a").Should().BeNull();
    }

    [Fact]
    public void The_default_namespace_is_that_of_every_element_but_the_one_is_and_not_are_asked_of()
    {
        var bed = new SelectorBed("<p id=p class=c><svg id=s class=c><a id=i></a></svg><a id=h></a>");
        bed.Namespaces.Default = bed.NumberOf(ElementTree.HtmlNamespace);

        bed.Ids("a").Should().Be("h");
        bed.Ids("*|a").Should().Be("i h");
        bed.Ids(".c").Should().Be("p");
        bed.Ids("*|*:is(.c)").Should().Be("p s");
        bed.Ids("*|*:is(*.c)").Should().Be("p");
        bed.Ids("*|*:is(.c *|a)").Should().Be("i h");
        bed.Ids("*|a:not([id=h])").Should().Be("i");
        bed.Ids("*|a:is(#s > *|*)").Should().BeEmpty("the left of a selector is of the default namespace");
        bed.Ids("[id=s], *|*[id=i]").Should().Be("i");
    }
}
