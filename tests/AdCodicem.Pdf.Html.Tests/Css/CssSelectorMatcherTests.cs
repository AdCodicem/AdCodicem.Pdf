using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Tests;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>Which elements a selector matches (Selectors 4, sections 4 to 15; HTML, 4.16.2 and 4.16.3).</summary>
public class CssSelectorMatcherTests
{
    private const string List = "<!DOCTYPE html><ul id=u class='a b'><li id=1 class=x><li id=2><li id=3 class='x y'><li id=4><p id=p class=x>t</p><li id=5 class=x></ul><p id=q></p>";

    [Theory]
    [InlineData("li", "1 2 3 4 5")]
    [InlineData("LI", "1 2 3 4 5")]
    [InlineData("#\\33 ", "3")]
    [InlineData(".x", "1 3 p 5")]
    [InlineData(".X", "")]
    [InlineData(".x.y", "3")]
    [InlineData(".b.a", "u")]
    [InlineData("ul p", "p")]
    [InlineData("ul > p", "")]
    [InlineData("body > p", "q")]
    [InlineData("li + .x", "3 5")]
    [InlineData(".x ~ .x", "3 5")]
    [InlineData(".y ~ li", "4 5")]
    [InlineData("ul + p", "q")]
    [InlineData("ul.a > li.x + li ~ li > p", "p")]
    [InlineData("body li.y ~ li p", "p")]
    [InlineData(".y > p", "")]
    [InlineData(":is(#p, li.y)", "3 p")]
    [InlineData(":where(ul, p):not(.x)", "u q")]
    [InlineData("li:not(.x, #\\32 )", "4")]
    [InlineData("li:not(.y ~ li)", "1 2 3")]
    [InlineData(":is()", "")]
    [InlineData("p:not(:is())", "p q")]
    [InlineData(":root", "html")]
    [InlineData(":scope > body", "body")]
    [InlineData("li:empty", "1 2 3 5")]
    [InlineData("li:first-child", "1")]
    [InlineData("li:last-child", "5")]
    [InlineData("p:only-child", "p")]
    [InlineData("p:first-of-type", "p q")]
    [InlineData("body > :last-of-type", "u q")]
    [InlineData("body > :only-of-type", "u q")]
    [InlineData("li:only-of-type", "")]
    [InlineData("li:nth-child(odd)", "1 3 5")]
    [InlineData("li:nth-last-child(-n+2)", "4 5")]
    [InlineData("li:nth-of-type(3n+2)", "2 5")]
    [InlineData("li:nth-last-of-type(2)", "4")]
    [InlineData("li:nth-child(2 of .x)", "3")]
    [InlineData(":nth-child(even of .x)", "3")]
    [InlineData("li:nth-last-child(1 of .x)", "5")]
    [InlineData("li:nth-last-child(3 of .x)", "1")]
    [InlineData("li:nth-child(0n+1 of :not(.x))", "2")]
    [InlineData("html:first-child:last-child:nth-child(1):nth-last-child(1):first-of-type:last-of-type", "html")]
    [InlineData("html:nth-child(1 of html), html:nth-last-child(1 of :root)", "html")]
    [InlineData("li:has(p)", "4")]
    [InlineData(":has(> p)", "body 4")]
    [InlineData("li:has(+ .x)", "2 4")]
    [InlineData("li:has(~ .y)", "1 2")]
    [InlineData(":has(.y)", "html body u")]
    [InlineData("ul:has(> li > p)", "u")]
    [InlineData("ul:has(> p)", "")]
    [InlineData("body:has(.y ~ li p)", "body")]
    [InlineData("li:has(~ li > p)", "1 2 3")]
    [InlineData("li:has(+ li + li.y)", "1")]
    [InlineData("li:has(+ li > p)", "3")]
    [InlineData(":has(ul > p)", "")]
    [InlineData(":has(body ul)", "html")]
    [InlineData("li:has(ul p)", "")]
    [InlineData("li:not(:has(p)):not(.x)", "2")]
    [InlineData(":has(> #u, > #p)", "body 4")]
    [InlineData("html:has(+ *), html:has(~ *)", "")]
    [InlineData("p:has(*)", "")]
    [InlineData("li:hover, :not(li:hover):root", "html")]
    [InlineData("::-webkit-scrollbar, ::selection", "")]
    [InlineData("p::before", "p q")]
    [InlineData("p::before:hover", "")]
    public void A_selector_matches_the_elements_it_describes(string selector, string ids) => new SelectorBed(List).Ids(selector).Should().Be(ids);

    [Theory]
    [InlineData("[a]", "1 2 3 4 5 6")]
    [InlineData("[a=b]", "1")]
    [InlineData("[a=B]", "")]
    [InlineData("[a=B i]", "1")]
    [InlineData("[A=b]", "1")]
    [InlineData("[a='']", "6")]
    [InlineData("[a~=c]", "2")]
    [InlineData("[a~=C i]", "2")]
    [InlineData("[a~='b c']", "")]
    [InlineData("[a~='']", "")]
    [InlineData("[a|=b]", "1 3")]
    [InlineData("[a|=B i]", "1 3")]
    [InlineData("[a|='']", "6")]
    [InlineData("[a^=b]", "1 2 3 4")]
    [InlineData("[a^=BC i]", "4")]
    [InlineData("[a$=c]", "2 3 4")]
    [InlineData("[a$=BC i]", "4")]
    [InlineData("[a$=aaaaaaaa]", "")]
    [InlineData("[a*=' ']", "2")]
    [InlineData("[a*=C i]", "2 3 4")]
    [InlineData("[a*=É i]", "")]
    [InlineData("[a*=é i]", "5")]
    [InlineData("[a*='@' i]", "")]
    [InlineData("[a^=''], [a$=''], [a*=''], [a*='' i]", "")]
    [InlineData("[type=TEXT]", "1")]
    [InlineData("[type=TEXT s]", "")]
    [InlineData("[type=text s]", "1")]
    [InlineData("[data-a=TEXT]", "")]
    [InlineData("[viewBox]", "s v")]
    [InlineData("[viewbox]", "v")]
    [InlineData("[href]", "")]
    [InlineData("[*|href]", "u")]
    [InlineData("[xlink|href='#a']", "u")]
    [InlineData("[xlink|href=b]", "")]
    [InlineData("[xlink|id]", "")]
    [InlineData("[*|id=u]", "u")]
    public void An_attribute_is_compared_as_its_operator_and_its_element_say(string selector, string ids)
    {
        var bed = new SelectorBed(
            "<p id=1 a=b type=text data-a=text><p id=2 a='b c'><p id=3 a=b-c><p id=4 a=bc><p id=5 a=aé`><p id=6 a=''>"
            + "<svg id=s viewbox='0 0 1 1' TYPE=Text><use id=u xlink:href='#a' /></svg><p id=v viewBox=1>");
        bed.Namespaces.Declare("xlink", bed.NumberOf("http://www.w3.org/1999/xlink"));

        bed.Ids(selector).Should().Be(ids);
    }

    [Fact]
    public void A_name_is_in_any_case_on_an_element_of_HTML_alone()
    {
        var bed = new SelectorBed("<div id=d><svg id=s><linearGradient id=g></linearGradient></svg></div>");

        bed.Ids("DIV").Should().Be("d");
        bed.Ids("linearGradient").Should().Be("g");
        bed.Ids("lineargradient").Should().BeEmpty();
        bed.Ids("DIV linearGradient, Div > SVG").Should().Be("g");
    }

    [Theory]
    [InlineData("<!DOCTYPE html>", ".Foo", "a")]
    [InlineData("<!DOCTYPE html>", ".foo", "")]
    [InlineData("<!DOCTYPE html>", "#A", "")]
    [InlineData("", ".Foo", "a")]
    [InlineData("", ".foo", "a")]
    [InlineData("", "#A, #a", "a")]
    [InlineData("", ".FOO b", "b")]
    [InlineData("", ".É", "")]
    public void Ids_and_classes_are_in_any_case_in_quirks_mode_alone(string doctype, string selector, string ids) =>
        new SelectorBed(doctype + "<p id=a class='Foo é'><b id=b></b>").Ids(selector).Should().Be(ids);

    [Theory]
    [InlineData("fr", "1")]
    [InlineData("FR", "1")]
    [InlineData("de", "2 3")]
    [InlineData("de-CH", "2")]
    [InlineData("de-Latn-CH", "2")]
    [InlineData("'*-CH'", "2")]
    [InlineData("'*-ch', fr", "1 2")]
    [InlineData("'de-*-CH'", "2")]
    [InlineData("de-DE", "")]
    [InlineData("de-de", "")]
    [InlineData("'*'", "1 2 3 5 6")]
    [InlineData("''", "html head body 4")]
    [InlineData("en", "5 6")]
    [InlineData("en-GB", "6")]
    [InlineData("en-x-GB", "")]
    [InlineData("e", "")]
    public void A_language_is_in_a_range_by_its_parts(string ranges, string ids)
    {
        var bed = new SelectorBed("<p id=1 lang=fr><p id=2 lang=de-Latn-CH><p id=3 lang=de-x-DE><p id=4 lang=''><svg id=5 xml:lang=en lang=fr><g id=6 lang=en-GB></g></svg>");

        bed.Ids($":lang({ranges})").Should().Be(ids);
    }

    [Theory]
    [InlineData("<meta http-equiv=Content-Language content=' fr x'>", "html head meta body p")]
    [InlineData("<meta http-equiv=content-language content='fr,en'>", "")]
    [InlineData("<meta http-equiv=content-language content='en,fr'><meta http-equiv=content-language content=fr>", "html head meta meta body p")]
    [InlineData("<meta http-equiv=content-language content=en><meta http-equiv=content-language content=fr>", "html head meta meta body p")]
    [InlineData("<meta http-equiv=content-language content=fr><meta http-equiv=content-language content=en>", "")]
    [InlineData("<meta http-equiv=content-language content=fr><meta http-equiv=content-language content=' '>", "html head meta meta body p")]
    [InlineData("<meta http-equiv=content-language>", "")]
    [InlineData("<meta http-equiv=refresh content=fr>", "")]
    [InlineData("<meta name=a content=fr>", "")]
    public void A_language_nothing_says_is_the_documents(string head, string ids) =>
        new SelectorBed(head + "<p><b lang=''>").Ids(":lang(fr)").Should().Be(ids);

    [Theory]
    [InlineData("<p id=a>", "")]
    [InlineData("<p id=a dir=rtl><b id=b></b><b id=c dir=ltr></b><svg id=s dir=ltr></svg>", "a b s")]
    [InlineData("<p id=a dir=RTL>", "a")]
    [InlineData("<p id=a dir=auto>12 א b", "a")]
    [InlineData("<p id=a dir=auto>b א", "")]
    [InlineData("<p id=a dir=auto><!-- b -->א", "a")]
    [InlineData("<p id=a dir=auto><svg id=s><![CDATA[א]]></svg>", "a s")]
    [InlineData("<p id=a dir=auto><b id=b>ش</b>", "a b")]
    [InlineData("<p id=a dir=auto><bdi id=b>ش</bdi> a", "b")]
    [InlineData("<p id=a dir=auto><b id=b dir=ltr>a</b><script>a</script><style>a</style><textarea id=t>a</textarea>ش", "a script style t")]
    [InlineData("<p id=a dir=auto>12<b id=b>a</b>ش", "")]
    [InlineData("<bdi id=a>12</bdi><p id=b dir=rtl><bdi id=c>12</bdi><b id=d dir=x></b>", "b d")]
    [InlineData("<p dir=rtl id=p><input id=a><input id=b type=TEL><input id=c type=tel dir=auto value=ش><input id=d dir=auto value=a><input id=e dir=auto type=number value=ش>", "p a c")]
    [InlineData("<textarea id=a dir=auto>ش</textarea><textarea id=b dir=auto></textarea>", "a")]
    public void A_direction_is_an_attributes_or_the_first_letters_of_a_text(string html, string ids)
    {
        var bed = new SelectorBed(html);

        bed.Ids(":dir(rtl)").Should().Be(ids);
        bed.Match(":dir(ltr)").Should().HaveCount(bed.Tree.Count - bed.Match(":dir(rtl)").Count);
        bed.Match(":dir(auto)").Should().BeEmpty();
    }

    [Theory]
    [InlineData(":link", "<a id=a href><a id=b><area id=c href=x><svg><a id=d xlink:href=x /><a id=e href=x /><a id=f /></svg><link href=x>", "a c d e")]
    [InlineData(":any-link", "<a id=a href>", "a")]
    [InlineData(":defined", "<x-a id=a></x-a><b id=b is=x-b></b><u id=c></u><svg id=d><x-y id=e /></svg>", "html head body c d e")]
    [InlineData(":not(:defined)", "<font-face></font-face><annotation-xml></annotation-xml><x-a id=a></x-a>", "a")]
    [InlineData("button:default", "<form><button id=a command=show-modal></button><button id=b commandfor=x></button><button id=c command=x type=submit></button></form>", "c")]
    [InlineData("[*|type=checkbox]", "<input type=CHECKBOX><input id=a type=checkbox>", "a")]
    [InlineData(":checked", "<input id=a type=checkbox checked><input id=b type=checkbox><input id=c checked><input id=d type=RADIO checked>", "a d")]
    [InlineData(":checked", "<input id=a type=radio name=x checked><input id=b type=radio name=x checked><form><input id=c type=radio name=x checked></form>", "b c")]
    [InlineData(":checked", "<select><option id=a disabled><option id=b><option id=c></select>", "b")]
    [InlineData(":checked", "<select><option id=a selected><option id=b selected><option id=c></select>", "b")]
    [InlineData(":checked", "<select multiple><option id=a selected><option id=b selected><option id=c></select>", "a b")]
    [InlineData(":checked", "<select size=2><option id=a><option id=b></select><select size=1><option id=c></select><select size=x><option id=d></select>", "c d")]
    [InlineData(":checked", "<select disabled><option id=a><option id=b></select>", "a")]
    [InlineData(":checked", "<select><optgroup disabled><option id=a></optgroup><optgroup><option id=b></optgroup></select>", "b")]
    [InlineData(":indeterminate", "<input id=a type=radio name=x><input id=b type=radio name=x><input id=c type=radio name=y><input id=d type=radio name=y checked><input id=e type=radio><progress id=f></progress><progress id=g value=1></progress><input id=h type=checkbox>", "a b e f")]
    [InlineData(":default", "<form id=f><input id=a type=submit><button id=b></button></form><button id=c form=f></button><form><button id=d type=button></button><button id=e type=reset></button><button id=g></button></form><button id=h></button>", "a g")]
    [InlineData(":default", "<button id=z form=f></button><form id=f><input id=a type=image></form><input id=b type=checkbox checked><input id=c type=radio checked><select><option id=d selected></select>", "z b c d")]
    [InlineData(":default", "<form id=f></form><button id=a form=x></button><p id=q></p><button id=b form=q></button>", "")]
    [InlineData(":disabled", "<fieldset id=f disabled><legend id=l><input id=a></legend><legend><input id=b></legend><input id=c><fieldset id=g></fieldset></fieldset><button id=d disabled></button><a id=z disabled>", "f b c g d")]
    [InlineData(":disabled", "<fieldset disabled><svg><foreignObject><input id=a></foreignObject></svg></fieldset>", "fieldset a")]
    [InlineData(":read-write", "<p id=a contenteditable=TRUE></p><p id=b contenteditable=plaintext-only></p>", "a b")]
    [InlineData(":disabled", "<fieldset disabled id=f><legend><fieldset id=g><input id=a></fieldset></legend></fieldset>", "f")]
    [InlineData(":disabled", "<select id=s disabled><optgroup id=g disabled><option id=a></optgroup><option id=b disabled><option id=c></select><textarea id=t disabled></textarea>", "s g a b c t")]
    [InlineData(":disabled", "<optgroup disabled id=g><div><option id=a></div></optgroup>", "g a")]
    [InlineData(":enabled", "<select id=s><optgroup id=g><option id=a></optgroup></select><textarea id=t></textarea><fieldset id=f></fieldset><p>", "s g a t f")]
    [InlineData(":required", "<input id=a required><select id=b required></select><textarea id=c required></textarea><input id=d type=hidden required><p required>", "a b c")]
    [InlineData(":optional", "<input id=a><select id=b></select><textarea id=c></textarea><input id=e required>", "a b c")]
    [InlineData(":read-write", "<input id=a><input id=b readonly><input id=c disabled><input id=d type=checkbox><textarea id=e></textarea><textarea id=f readonly></textarea><p id=g contenteditable><b id=h></b><i id=i contenteditable=false></i><u id=j contenteditable=x></u><input id=k type=checkbox></p>", "a e g h j")]
    [InlineData("p:is(b:unknown, p)", "<p id=a>", "a")]
    [InlineData(":is(p:not(b, :unknown), p)", "<p id=a><b id=b>", "a")]
    [InlineData("details:not(:open) > b, dialog:open", "<details open><b id=a></b></details><details><b id=b></b></details><dialog id=c open></dialog><p id=d open>", "b c")]
    [InlineData("p:not(:host), p:not(:state(x))", "<p id=a>", "a")]
    [InlineData(":read-only", "<input id=a><input id=b readonly><svg></svg>", "html head body b")]
    [InlineData(":placeholder-shown", "<input id=a placeholder=x><input id=b placeholder=x value=''><input id=c placeholder=x value=y><input id=d><input id=e type=checkbox placeholder=x><textarea id=f placeholder=x></textarea><textarea id=g placeholder=x>y</textarea><textarea id=h></textarea>", "a b f")]
    public void A_state_is_what_the_attributes_say_before_anyone_acts(string selector, string html, string ids) => new SelectorBed(html).Ids(selector).Should().Be(ids);

    [Fact]
    public void A_selector_that_seeks_what_is_not_there_stops_at_the_guard_and_says_it()
    {
        // Each b looks for a d after a c in all that follows it.
        var bed = new SelectorBed(new StringBuilder("<i class=x></i>").Insert(0, "<b></b><c></c>", 20_000).ToString(), maxSteps: 1_000_000);
        var bomb = bed.Parse("b:has(~ c + c ~ i)")![0];
        var left = bed.Parse("c + i")![0];
        var own = bed.Parse("i.x")![0];
        var matcher = bed.Matcher();
        var used = ThreadCpuTime.Used;

        for (var element = 0; element < bed.Tree.Count; element++)
        {
            matcher.Matches(bomb, element).Should().BeFalse();
        }

        (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(5));
        bed.Findings.All.Should().ContainSingle().Which.Should().Be((
            PdfDiagnosticSeverity.Warning,
            PdfDiagnosticCode.LimitSelectorCost,
            bed.Findings.All[0].Message,
            "a.css",
            1,
            1));
        bed.Findings.All[0].Message.Should().Contain("PdfRenderLimits.MaxSelectorMatchingSteps");

        var last = bed.Tree.Count - 1;
        matcher.Matches(own, last).Should().BeTrue("it asks of the element alone");
        matcher.Matches(left, last).Should().BeFalse("it asks of another");
        bed.Matcher().Matches(left, last).Should().BeTrue();
    }

    [Theory]
    [InlineData("i:not(b)")]
    [InlineData("i:is(i)")]
    [InlineData("i:nth-child(n of i)")]
    [InlineData("i:nth-last-child(n of i)")]
    [InlineData("i:has(~ b)")]
    [InlineData("b + i")]
    public void Past_the_guard_what_asks_of_other_selectors_or_elements_matches_nothing(string selector)
    {
        const string html = "<b></b><i></i><b></b>";
        new SelectorBed(html).Match(selector).Should().ContainSingle();

        new SelectorBed(html, maxSteps: 0).Match(selector).Should().BeEmpty();
    }

    /// <summary>The last of two steps, what an element alone is asked goes on to, is the 128th part of 64ths.</summary>
    [Theory]
    [InlineData("[z]", "", 112, 0)]
    [InlineData(":lang(a)", "lang", 0, 103)]
    [InlineData(":lang(bbbbbbbbbbb)", "lang", 0, 93)]
    [InlineData(":lang(b, c)", "lang", 0, 47)]
    [InlineData("[title~=b]", "title", 0, 13)]
    [InlineData("[title*=bbb]", "title", 0, 37)]
    public void What_is_read_of_an_element_alone_is_counted_by_its_length(string selector, string attribute, int attributes, int length)
    {
        Reaches(0).Should().BeFalse("it takes the two steps");
        Reaches(1).Should().BeTrue("it takes more");

        bool Reaches(int more)
        {
            var names = string.Concat(Enumerable.Range(0, attributes == 0 ? 0 : attributes + more).Select(index => $" a{index}"));
            var value = attribute.Length == 0 ? string.Empty : $" {attribute}={new string('a', length + more)}";
            var bed = new SelectorBed($"<p{names}{value}>", maxSteps: 1);
            var asked = bed.Parse(selector)![0];
            var matcher = bed.Matcher();
            matcher.Matches(asked, bed.Tree.Count - 1);

            return matcher.IsSpent;
        }
    }

    [Theory]
    [InlineData("=")]
    [InlineData("^=")]
    [InlineData("$=")]
    [InlineData("|=")]
    public void A_value_compared_with_a_text_is_counted_by_the_shorter(string operation)
    {
        IsSpent(asked: 1, 1_000_000).Should().BeFalse("no more than a character is read of an image written in an attribute");
        IsSpent(asked: 111, 111).Should().BeFalse("it takes the two steps");
        IsSpent(asked: 112, 112).Should().BeTrue("it takes more");

        bool IsSpent(int asked, int length)
        {
            var bed = new SelectorBed($"<img src={new string('a', length)}>", maxSteps: 1);
            var selector = bed.Parse($"[src{operation}{new string('a', asked)}]")![0];
            var matcher = bed.Matcher();
            matcher.Matches(selector, bed.Tree.Count - 1);

            return matcher.IsSpent;
        }
    }

    [Theory]
    [InlineData("p")]
    [InlineData("[title]")]
    [InlineData("[title=a]")]
    [InlineData(":lang(fr)")]
    [InlineData(":first-child")]
    public void Past_the_guard_what_asks_of_the_element_alone_goes_on_until_as_many_steps_were_taken(string selector)
    {
        var bed = new SelectorBed("<p title=a lang=fr>", maxSteps: 100);
        var own = bed.Parse(selector)![0];
        var left = bed.Parse("body > p")![0];
        var matcher = bed.Matcher();
        var last = bed.Tree.Count - 1;

        while (matcher.Matches(left, last))
        {
        }

        bed.Findings.All.Should().ContainSingle();
        matcher.Matches(own, last).Should().BeTrue();

        for (var asked = 0; asked < 1_000; asked++)
        {
            matcher.Matches(own, last);
        }

        matcher.IsSpent.Should().BeTrue();
        matcher.Matches(own, last).Should().BeFalse();
        bed.Findings.All.Should().ContainSingle("it is said once");
    }

    [Fact]
    public void An_element_of_many_classes_and_of_many_children_is_read_once()
    {
        var html = $"<div class='{new StringBuilder().Insert(0, "a ", 100_000)}'>{new StringBuilder().Insert(0, "<b></b>", 100_000)}</div>";
        var used = ThreadCpuTime.Used;

        new SelectorBed(html).Match("div > b").Should().HaveCount(100_000);

        (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Each_selector_a_has_is_remembered_for_is_counted_at_each_question()
    {
        var bed = new SelectorBed(new StringBuilder().Insert(0, "<p></p>", 200).Insert(0, "<b></b>", 200).ToString(), maxSteps: 1_000_000);

        bed.Match($"b:has({string.Join(',', Enumerable.Repeat("x", 1_000))}) ~ p").Should().BeEmpty();

        bed.Findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitSelectorCost);
    }

    [Theory]
    [InlineData("p:nth-last-child(2 of .x)")]
    [InlineData("p:nth-child(3 of .x)")]
    [InlineData("p:not(:not(#c))")]
    [InlineData("p:has(+ #d)")]
    public void The_guard_reached_anywhere_makes_a_selector_match_less_and_never_another_element(string selector)
    {
        for (var steps = 0; steps < 60; steps++)
        {
            new SelectorBed("<p id=a class=x><p id=b class=x><p id=c class=x><p id=d class=x><p id=e>", steps).Ids(selector).Should().BeOneOf("c", string.Empty);
        }
    }

    [Fact]
    public void What_was_not_found_in_an_element_is_not_looked_for_there_again()
    {
        var bed = new SelectorBed($"{new StringBuilder().Insert(0, "<div>", 300)}{new StringBuilder().Insert(0, "<b></b>", 10_000)}", maxSteps: 7_000_000);

        bed.Match("div:has(x) b").Should().BeEmpty();

        bed.Findings.All.Should().BeEmpty();
    }

    [Theory]
    [InlineData("div:has(x)", 50_000, "what none of its descendants is, none of theirs is")]
    [InlineData("div:has(b)", 50_000, "what is in an element is in all it is in")]
    [InlineData(".absent i", 5_000, "an ancestor no element has is not looked for")]
    public void The_work_of_one_answer_is_not_done_again(string selector, int steps, string because)
    {
        var bed = new SelectorBed($"{new StringBuilder().Insert(0, "<div>", 300)}{new StringBuilder().Insert(0, "<i></i>", 1_000)}<b>", steps);

        bed.Match(selector);

        bed.Findings.All.Should().BeEmpty(because);
    }

    [Fact]
    public void What_was_found_in_an_element_is_found_in_all_it_is_in()
    {
        var bed = new SelectorBed($"<section>{new StringBuilder().Insert(0, "<i></i>", 1_000)}<p><x></x></p></section>", 1_000);
        var selector = bed.Parse(":has(x)")![0];
        var matcher = bed.Matcher();

        matcher.Matches(selector, bed.Tree.Count - 2).Should().BeTrue();
        matcher.Matches(selector, bed.Tree.Count - 1_003).Should().BeTrue();

        bed.Findings.All.Should().BeEmpty("the section, asked after the paragraph, is not gone through");
    }

    [Fact]
    public void Each_element_looked_at_is_counted()
    {
        var bed = new SelectorBed($"{new StringBuilder().Insert(0, "<div>", 300)}{new StringBuilder().Insert(0, "<i></i>", 1_000)}", 200_000);

        bed.Match("div:has(> x b)").Should().BeEmpty();

        bed.Findings.All.Should().ContainSingle("300 elements look for it in a thousand each");
    }

    [Fact]
    public void No_ancestor_is_looked_for_around_the_element_asked()
    {
        var bed = new SelectorBed($"<x>{new StringBuilder().Insert(0, "<div>", 300)}<p>{new StringBuilder().Insert(0, "<i></i>", 1_000)}", 10_000);

        bed.Match("p:has(> x i)").Should().BeEmpty();

        bed.Findings.All.Should().BeEmpty();
    }

    [Theory]
    [InlineData("p:nth-child(1 of p)")]
    [InlineData("p:has(x)")]
    public void What_is_kept_for_each_element_is_counted(string text)
    {
        var bed = new SelectorBed($"<p></p><div>{new StringBuilder().Insert(0, "<i></i>", 1_000)}</div>", 100);

        var selector = bed.Parse(text)![0];

        bed.Matcher().Matches(selector, bed.Tree.Count - 1_002).Should().BeFalse();

        bed.Findings.All.Should().ContainSingle();
    }

    [Fact]
    public void A_has_of_more_than_one_compound_asked_of_an_element_says_nothing_of_what_is_around_it()
    {
        var bed = new SelectorBed("<div><p><b></b></p></div>");
        var selector = bed.Parse(":has(p b)")![0];
        var matcher = bed.Matcher();

        matcher.Matches(selector, bed.Tree.Count - 2).Should().BeFalse("the paragraph is not in itself");
        matcher.Matches(selector, bed.Tree.Count - 3).Should().BeTrue();
    }

    [Fact]
    public void What_is_not_looked_for_past_the_guard_is_not_counted()
    {
        var bed = new SelectorBed($"<p>{new StringBuilder().Insert(0, "<i></i>", 1_000)}", 300);
        var has = bed.Parse(":has(x)")![0];
        var type = bed.Parse("p")![0];
        var matcher = bed.Matcher();
        var element = bed.Tree.Count - 1_001;

        for (var i = 0; i < 1_000; i++)
        {
            matcher.Matches(has, element).Should().BeFalse();
        }

        matcher.Matches(type, element).Should().BeTrue();
    }

    [Fact]
    public void A_negation_holds_to_the_last_step_allowed()
    {
        var reached = new List<bool>();

        for (var length = 1; length <= 128; length++)
        {
            var text = new string('a', length);
            var bed = new SelectorBed($"<p title={text}>", maxSteps: 2);
            var matches = bed.Matcher().Matches(bed.Parse($"p:not(b)[title={text}]")![0], bed.Tree.Count - 1);

            matches.Should().Be(bed.Findings.All.Count == 0);
            reached.Add(!matches);
        }

        reached.Should().BeInAscendingOrder().And.Contain(true).And.Contain(false);
    }

    [Fact]
    public void A_guard_lifted_bounds_nothing()
    {
        var bed = new SelectorBed($"<p title={new string('a', 1_000_000)}>", int.MaxValue);

        bed.Match($"[title*={new string('b', 500_000)}]").Should().BeEmpty();

        bed.Findings.All.Should().BeEmpty();
    }

    [Fact]
    public void Rules_without_number_asked_of_elements_without_number_stop_at_twice_the_guard()
    {
        // Sixteen questions a step: few enough steps for the bound on time to hold while the runtime has not optimized the code yet, which a busy suite delays.
        // With nothing to stop them, they would be four billion.
        var bed = new SelectorBed(new StringBuilder().Insert(0, "<b>x</b>", 20_000).ToString(), maxSteps: 200_000);
        var index = new CssRuleIndex(bed.Selectors, bed.Tree.IsQuirky);
        var all = bed.Parse("*")![0];
        var used = ThreadCpuTime.Used;

        for (var rule = 0; rule < 200_000; rule++)
        {
            index.Add(all, rule);
        }

        var matcher = bed.Matcher();
        var matches = new List<CssMatch>();
        var count = 0L;

        for (var element = 0; element < bed.Tree.Count; element++)
        {
            matches.Clear();
            index.Match(matcher, element, matches);
            count += matches.Count;
        }

        (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(5));
        count.Should().BeInRange(1, 4_000_000);
        bed.Findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitSelectorCost);
    }

    [Fact]
    public void The_guard_reached_while_places_are_counted_leaves_none()
    {
        const string html = "<b></b><i></i><b></b>";
        var steps = new SelectorBed(html).Tree.Count;
        var bed = new SelectorBed(html, steps + 2);
        bed.Match("b:nth-child(1 of b)").Should().BeEmpty();

        bed.Findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitSelectorCost);
        new SelectorBed(html, steps + 10).Ids("b:nth-child(1 of b)").Should().Be("b");
    }

    [Fact]
    public void The_greatest_limit_bounds_nothing() => new SelectorBed("<b></b><i></i>", int.MaxValue).Ids("b + i:has(~ i), b + i").Should().Be("i");

    [Theory]
    [InlineData("accept accept-charset align alink axis bgcolor charset checked clear codetype color compact declare defer dir direction disabled enctype face frame hreflang http-equiv lang language link media method multiple nohref noresize noshade nowrap readonly rel rev rules scope scrolling selected shape target text type valign valuetype vlink", true)]
    [InlineData("id class title href name value alt src accesskey action content coords data for headers label style summary usemap width size rows start span", false)]
    public void The_values_html_compares_in_any_case_are_those_of_the_attributes_it_names(string names, bool isAnyCase)
    {
        var table = names.Split(' ');

        foreach (var name in table)
        {
            new SelectorBed($"<p {name}=Xy>").Match($"p[{name}=xY]").Should().HaveCount(isAnyCase ? 1 : 0, name);
            new SelectorBed($"<svg><g {name}=Xy>").Match($"g[{name}=xY]").Should().BeEmpty(name);

            foreach (var other in Misspelled.Of(name, table))
            {
                new SelectorBed($"<p {other}=Xy>").Match($"p[{other}=xY]").Should().BeEmpty(other);
            }
        }
    }

    [Theory]
    [InlineData("checkbox radio file image range color number date month week time datetime-local", false)]
    [InlineData("text search url email password hidden submit reset button other", true)]
    public void The_direction_of_a_field_is_its_value_s_where_it_holds_text(string types, bool isFromValue)
    {
        var table = types.Split(' ');

        foreach (var type in table)
        {
            new SelectorBed($"<input dir=auto type={type} value=\u05D0>").Match("input:dir(rtl)").Should().HaveCount(isFromValue ? 1 : 0, type);

            foreach (var other in Misspelled.Of(type, table))
            {
                new SelectorBed($"<input dir=auto type={other} value=\u05D0>").Match("input:dir(rtl)").Should().ContainSingle(other);
            }
        }
    }

    [Theory]
    [InlineData("text search tel url email password number", true, true, true)]
    [InlineData("date month week time datetime-local", true, true, false)]
    [InlineData("checkbox radio file", false, true, false)]
    [InlineData("hidden range color submit image reset button", false, false, false)]
    public void What_a_field_can_be_asked_is_its_type_s(string types, bool isWritable, bool isOptional, bool showsPlaceholder)
    {
        var table = types.Split(' ');

        foreach (var type in table)
        {
            Of(type).Should().Be((isWritable, isOptional, showsPlaceholder), type);
            Misspelled.Of(type, table).Select(Of).Should().AllBeEquivalentTo((true, true, true), "a type that is none is a text's");
        }

        static (bool IsWritable, bool IsOptional, bool ShowsPlaceholder) Of(string type)
        {
            var bed = new SelectorBed($"<input type={type} placeholder=x>");

            return (bed.Match("input:read-write").Count == 1, bed.Match("input:optional").Count == 1, bed.Match("input:placeholder-shown").Count == 1);
        }
    }

    [Theory]
    [InlineData("annotation-xml color-profile font-face font-face-src font-face-uri font-face-format font-face-name missing-glyph")]
    public void A_name_with_a_hyphen_is_a_custom_element_s_but_for_those_of_SVG_and_MathML(string names)
    {
        var table = names.Split(' ');

        foreach (var name in table)
        {
            new SelectorBed($"<{name}>").Match(":not(:defined)").Should().BeEmpty(name);

            foreach (var other in Misspelled.Of(name, table).Where(other => other.Contains('-') && char.IsAsciiLetter(other[0])))
            {
                new SelectorBed($"<{other}>").Match(":not(:defined)").Should().ContainSingle(other);
            }
        }
    }

    [Theory]
    [InlineData("a area details dialog form progress fieldset optgroup option button input select textarea")]
    public void An_element_has_the_states_of_its_name_alone(string names)
    {
        var table = names.Split(' ');

        foreach (var other in table.SelectMany(name => Misspelled.Of(name, table)).Where(other => char.IsAsciiLetter(other[0])))
        {
            new SelectorBed($"<{other} href open required>").Match($"{other}:is(:link, :open, :indeterminate, :enabled, :disabled, :required, :optional, :read-write)").Should().BeEmpty(other);
        }
    }

    [Theory]
    [InlineData("\u0627", true)]
    [InlineData("\uFB1D", true)]
    [InlineData("\uFE70", true)]
    [InlineData("\U00010800", true)]
    [InlineData("\U0001E900", true)]
    [InlineData("\u200F", true)]
    [InlineData("\u0661\u0627", true)]
    [InlineData("\u0661", false)]
    [InlineData("\U00016800", false)]
    [InlineData("\u13A0", false)]
    [InlineData("\u0905", false)]
    [InlineData("\uFB00", false)]
    [InlineData("\uFF21", false)]
    [InlineData("\U00010400", false)]
    [InlineData("\U0001D400", false)]
    [InlineData("\U00020000", false)]
    [InlineData("1 +", false)]
    public void A_character_has_the_direction_unicode_gives_it(string text, bool isRightToLeft) =>
        new SelectorBed($"<p dir=auto>1 {text}</p>").Match("p:dir(rtl)").Should().HaveCount(isRightToLeft ? 1 : 0);

    /// <summary>AngleSharp's own engine is a second referee, for the selectors it reads as Selectors 4 does: the root is the child of none to it.</summary>
    [Theory]
    [InlineData("invoice-fr.html")]
    [InlineData("report-fr.html")]
    [InlineData("contract-fr.html")]
    public void Selectors_match_the_elements_anglesharp_matches(string source)
    {
        var bed = new SelectorBed(File.ReadAllText(Path.Combine(Corpus.Root, "sources", source)));
        string[] selectors =
        [
            "*", "p", "td, th", "body > *", "div p", "table tr td", "tr + tr", "h1 ~ p", "[class]", "[class~=num]", "[lang|=fr]", "[id^=a]", "[style*=width]",
            "body :first-child", "body :last-child", "body :only-child", "tr:nth-child(2n+1)", "td:nth-last-child(2)", "td:first-of-type", "p:nth-of-type(3n)", ":not(p)", ":root > body",
            "table:has(thead)", "tr:has(> td + td)", "td:is(:first-child, :last-child)", "body :empty",
        ];

        foreach (var selector in selectors)
        {
            bed.Match(selector).Select(index => bed.Tree[index].Source).Should().Equal(bed.Document.QuerySelectorAll(selector), $"of {selector}");
        }
    }

    [Theory]
    [InlineData("<p>", ":has(b)")]
    [InlineData("<p>", ":has(p b)")]
    [InlineData("<b></b>", ":has(~ i)")]
    [InlineData("<b></b>", ":has(> i)")]
    [InlineData("<b></b>", "b:nth-child(2n of b)")]
    [InlineData("<b></b>", "b:nth-last-of-type(2n)")]
    [InlineData("<b>", "b b")]
    [InlineData("<b>", "i b")]
    [InlineData("<b></b>", "b b + b")]
    [InlineData("<div>", ":empty")]
    [InlineData("<div dir=auto>", ":dir(rtl)")]
    [InlineData("<fieldset disabled>", ":disabled")]
    [InlineData("<input type=radio name=a>", ":indeterminate")]
    [InlineData("<select><option>", ":checked")]
    public void A_document_of_one_piece_repeated_is_gone_through_within_the_guard(string piece, string selector)
    {
        var bed = new SelectorBed(new StringBuilder().Insert(0, piece, 20_000).ToString());
        var used = ThreadCpuTime.Used;

        bed.Match(selector);

        (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(10));
        bed.Findings.All.Should().BeEmpty();
    }

    [Fact]
    public void Matching_allocates_nothing_once_each_selector_was_asked()
    {
        var bed = new SelectorBed(List);
        var index = new CssRuleIndex(bed.Selectors, bed.Tree.IsQuirky);
        var list = bed.Parse("li, .x, #p, [id], ul > li:has(p), :nth-child(2 of .x), :nth-of-type(2), :lang(fr), :dir(rtl), :checked, [class~=Y i], :not(:is(p))")!;
        list.ForEach(selector => index.Add(selector, selector));
        var matcher = bed.Matcher();
        var matches = new List<CssMatch>();
        Ask();
        var before = GC.GetAllocatedBytesForCurrentThread();

        Ask();

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0);

        void Ask()
        {
            for (var element = 0; element < bed.Tree.Count; element++)
            {
                matches.Clear();
                index.Match(matcher, element, matches);
            }
        }
    }

    [Fact]
    public void An_empty_text_or_a_comment_leaves_an_element_empty_and_white_space_does_not()
    {
        var bed = new SelectorBed("<p id=a><p id=b> </p><p id=c><!-- x --></p><p id=d><b id=e></b></p>");

        bed.Ids("p:empty").Should().Be("a c");
    }
}
