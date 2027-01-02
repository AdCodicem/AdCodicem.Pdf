using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Layout;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Tests.Boxes;

/// <summary>What the strings and the running elements of a document count for, which is what holds them (docs/threat-model.md).</summary>
public sealed class NamedStringTests
{
    private readonly LayoutBench _bench = new();
    private readonly BoxSource _source = new(LayoutBench.Parse("<p>x"), "en");

    /// <summary>A string counts for 64 and its name, a text for its length and one more each time it is asked for.</summary>
    [Theory]
    [InlineData("s 'ab'", 72 + 3)]
    [InlineData("s 'ab', t 'ab'", (72 + 3) * 2)]
    [InlineData("NAME 'ab'", 72 + 10 + 3)]
    [InlineData("s counter(page) counter(pages)", 72 + 2)]
    [InlineData("s content()", 72 + 1 + 6)]
    [InlineData("s content() content()", 72 + ((1 + 6) * 2))]
    [InlineData("s content(first-letter)", 72 + 1 + 6 + 3)]
    [InlineData("s content(before)", 72 + 1 + 3)]
    [InlineData("s content(after)", 72 + 1)]
    public void A_string_counts_for_what_it_reads(string set, int length)
    {
        var generated = Generated(PdfRenderOptions.Default);
        var strings = generated.StringsOf(_bench.StyleOf($"string-set: {set.Replace("NAME", new string('n', 160), StringComparison.Ordinal)}"), _source, 1);

        generated.Complete(strings, (5, static () => "abcde"), new() { [CssPseudoElement.Before] = ["12"] }, _source.Element);

        generated.Added.Should().Be(length);
    }

    /// <summary>Each is looked for among those beside it: a section of as many names as it has room for would take the square of them.</summary>
    [Fact]
    public void The_elements_that_run_are_taken_out_of_their_section_for_a_bounded_number_of_names()
    {
        static string Running(int name) => $"<i style='position: running(n{name})'>{name}</i>";
        var root = LayoutBench.Parse($"<div>{string.Concat(Enumerable.Range(0, 1_030).Select(Running))}{Running(0)}</div>");
        var around = root.QuerySelector("div")!;
        IElement[] elements = [.. around.Children];

        _bench.BuildSection(root, new SectionBlocks());

        // The last of a name alone, which a page after may ask for.
        elements.Select((element, index) => (element, index)).Where(pair => pair.element.ParentElement is null).Select(pair => pair.index).Should().Equal([.. Enumerable.Range(1, 1_023), 1_030]);
    }

    /// <summary>Each page has room of its own, which is not kept for the next, as long as the limit was never reached.</summary>
    [Fact]
    public void A_page_gives_no_room_back_once_the_limit_is_reached()
    {
        var generated = Generated(PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapDocumentLength(100)).Build());
        var page = _bench.StyleOf(string.Empty);

        generated.StartPage(page, _source.Element);
        generated.StartPage(page, _source.Element);
        generated.TakeAgain(2_048, _source.Element).Should().BeTrue();
        generated.TakeAgain(1, _source.Element).Should().BeTrue();

        // All that is left, to the last.
        generated.TakeAgain(100 - generated.Added, _source.Element).Should().BeFalse();
        generated.StartPage(page, _source.Element);

        generated.TakeAgain(1, _source.Element).Should().BeFalse();
    }

    /// <summary>A node is one, a text its length, and what stylesheets add to it is in it.</summary>
    [Theory]
    [InlineData("<div style='position: running(h)'>ab<b></b></div>", 1 + 2 + 1)]
    [InlineData("<div style='position: running(h)' data-before=\"content: 'xyz'\">ab</div>", 1 + 2 + 4)]
    [InlineData("<p>abc</p><div style='position: running(h)'>ab</div>", 1 + 2)]
    [InlineData("<p data-before=\"content: 'xyz'\">abc</p><div style='position: running(h)'>ab</div>", 1 + 2)]
    [InlineData("<div style='position: running(h)'></div>", 0)]
    public void A_running_element_counts_for_all_that_is_in_it(string body, int length)
    {
        var box = _bench.BodyOf(body);
        var assignments = box.Starts.Concat(box.Content is BlockChildren children ? children.SelectMany(child => child.Ends) : []);

        assignments.OfType<RunningElement>().Should().ContainSingle().Which.Length.Should().Be(length);
    }

    /// <summary>The text of a document is kept no longer than an element asks for it.</summary>
    [Fact]
    public void A_text_is_kept_while_an_element_asks_for_it()
    {
        var text = new ElementText();
        text.Add("before");

        var outer = text.Start();
        outer.Should().Be(0);
        text.Add("a");
        var inner = text.Start();
        text.Add("b");
        text.From(inner).Should().Be("b");
        text.End();
        text.From(outer).Should().Be("ab");
        text.End();

        text.LengthFrom(0).Should().Be(0);
    }

    [Fact]
    public void A_text_of_what_is_not_displayed_is_kept_while_it_is_asked_for()
    {
        var text = new ElementText();
        text.Add("a");
        var hidden = text.Start();
        text.Add("b");

        text.EndHidden(hidden);
        text.Add("c");

        text.LengthFrom(0).Should().Be(0);
    }

    [Theory]
    [InlineData("A.", "A.")]
    [InlineData("(A", "(A")]
    [InlineData("\"", "")]
    [InlineData("", "")]
    public void The_first_letter_goes_with_the_punctuation_around_it(string text, string letter) =>
        ElementText.FirstLetterOf(text).ToString().Should().Be(letter);

    /// <summary>The space it came after is taken away, and the end of the line comes after both.</summary>
    [Fact]
    public void A_string_set_after_the_last_space_of_a_line_is_on_that_line()
    {
        var body = _bench.BodyOf("<div style='white-space: pre-line'>x <b style='string-set: s \"A\"'></b>\ny</div>");
        var content = body.Content is BlockChildren children && children.Single() is BlockBox { Content: InlineContent lines } ? lines : throw new InvalidOperationException("It has lines.");

        content.Text.Should().Be("x\ny");
        content.Marks.Should().ContainSingle().Which.Start.Should().Be(1);
    }

    /// <summary>It is out of the flow, as a box that is fixed is: the lines along the text it was in stay there (CSS Text Decoration 3, section 2.1).</summary>
    [Theory]
    [InlineData("position: running(h)", false)]
    [InlineData("position: relative", true)]
    public void A_running_element_has_no_lines_of_the_text_around_it(string style, bool isDecorated)
    {
        var around = new DecoratedStyle(_bench.StyleOf("text-decoration: underline"), Outer: null);

        (DecoratedStyle.In(_bench.StyleOf(style), around) is not null).Should().Be(isDecorated);
    }

    private GeneratedContent Generated(PdfRenderOptions options) =>
        new(_bench, new CounterStyles([]), new LimitGuard(options, new RenderFindings(10)), _ => new HtmlLocation("test", 1, 1), new CounterScopes());
}
