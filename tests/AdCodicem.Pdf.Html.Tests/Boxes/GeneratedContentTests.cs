using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Tests.Layout;

namespace AdCodicem.Pdf.Html.Tests.Boxes;

public class GeneratedContentTests
{
    [Theory]
    [InlineData("'a' 'b'", "ab")]
    [InlineData("'a' / 'said'", "a")]
    [InlineData("'a' 'b' / 'said'", "ab")]
    [InlineData("attr(data-x)", "x y")]
    [InlineData("'(' attr(data-x) ')'", "(x y)")]
    [InlineData("attr(data-none) '-'", "-")]
    [InlineData("attr(data-none, 'else')", "else")]
    [InlineData("attr(data-x, 'else')", "x y")]
    [InlineData("counter(page) 'a'", "\uFFFCa")]
    public void A_part_says_what_its_content_gives(string content, string expected) => TextsOf($"<p data-x='x y' data-before=\"content: {content}; white-space: pre\"></p>").Should().Equal(expected);

    [Theory]
    [InlineData("", "“‘‘’’”“”")]
    [InlineData("quotes: none", "")]
    [InlineData("quotes: '«' '»'", "«««»»»«»")]
    [InlineData("quotes: '«' '»' '‹' '›'", "«‹‹››»«»")]
    public void Quotes_open_and_close_in_the_order_of_the_document(string style, string expected)
    {
        const string Quoted = "data-before='content: open-quote' data-after='content: close-quote'";

        string.Concat(TextsOf($"<div style=\"{style}\"><q {Quoted}><q {Quoted}><q {Quoted}></q></q></q><q {Quoted}></q></div>")).Should().Be(expected);
    }

    [Fact]
    public void A_quote_that_is_not_open_is_not_closed_and_one_may_open_unseen() =>
        string.Concat(TextsOf("<p data-before='content: close-quote no-close-quote no-open-quote open-quote close-quote no-close-quote open-quote'></p>")).Should().Be("‘’“");

    [Fact]
    public void Text_added_past_the_length_of_a_document_is_left_out_and_reported_once()
    {
        var bench = new LayoutBench(new PdfRenderOptions { Limits = new PdfRenderLimits { MaxDocumentLength = 10 } });
        const string Part = "<p data-before=\"content: 'abcd'\"></p>";

        TextsOf(Part + Part + Part, bench).Should().Equal("abcd");
        bench.Limits.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitDocumentLength);
        bench.Limits[0].Message.Should().Contain("more than 10 characters").And.Contain("PdfRenderLimits.MaxDocumentLength");
        bench.Limits[0].Count.Should().Be(1, "what comes after is not reported again");
    }

    /// <summary>A rule of a few thousand items that say nothing costs as much as one that says something, for each element.</summary>
    [Fact]
    public void Items_that_say_nothing_are_counted()
    {
        var bench = new LayoutBench(new PdfRenderOptions { Limits = new PdfRenderLimits { MaxDocumentLength = 10 } });

        TextsOf("<p data-before=\"content: '' '' '' '' '' '' '' '' '' '' '' 'a'\"></p>", bench).Should().BeEmpty();
        bench.Limits.Should().ContainSingle();
    }

    [Fact]
    public void Text_added_up_to_the_length_of_a_document_is_there()
    {
        var bench = new LayoutBench(new PdfRenderOptions { Limits = new PdfRenderLimits { MaxDocumentLength = 10 } });

        TextsOf("<p data-before=\"content: 'abcdefgh'\"></p>", bench).Should().Equal("abcdefgh");
        bench.Limits.Should().BeEmpty();
    }

    [Fact]
    public void The_limit_is_an_exception_where_the_options_ask_for_one()
    {
        var bench = new LayoutBench(new PdfRenderOptions { ThrowOnLimit = true, Limits = new PdfRenderLimits { MaxDocumentLength = 3 } });

        FluentActions.Invoking(() => TextsOf("<p data-before=\"content: 'abcd'\"></p>", bench)).Should().Throw<PdfLimitExceededException>();
    }

    /// <summary>Gives the text of each content of a body that has any.</summary>
    private static List<string> TextsOf(string body, LayoutBench? bench = null)
    {
        List<string> texts = [];
        Gather((bench ?? new LayoutBench()).BodyOf(body));

        return texts;

        void Gather(BlockBox box)
        {
            switch (box.Content)
            {
                case InlineContent content:
                    if (content.Text.Length > 0)
                    {
                        texts.Add(content.Text);
                    }

                    break;
                case BlockChildren children:
                    foreach (var child in children)
                    {
                        Gather((BlockBox)child);
                    }

                    break;
                case null:
                    break;
            }
        }
    }
}
