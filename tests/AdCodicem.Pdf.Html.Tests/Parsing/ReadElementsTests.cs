using AdCodicem.Pdf.Html.Parsing;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.Html.Tests.Parsing;

public sealed class ReadElementsTests
{
    [Fact]
    public void What_is_before_an_element_goes_and_what_it_is_in_and_what_is_after_stay()
    {
        var document = Parse("<p>a</p><div><p>b</p>c<p id=x><i>d</i></p><p>e</p></div><p>f</p>");

        new ReadElements().LetGoBefore(document.GetElementById("x")!);

        document.DocumentElement.OuterHtml.Should().Be("<html><body><div><p id=\"x\"><i>d</i></p><p>e</p></div><p>f</p></body></html>");
    }

    [Fact]
    public void What_went_still_says_what_document_it_is_of_and_what_it_has()
    {
        var document = Parse("<p class=a>a</p><p id=x>b</p>");
        var gone = document.QuerySelector("p")!;

        new ReadElements().LetGoBefore(document.GetElementById("x")!);

        gone.Parent.Should().BeNull();
        (gone.Owner, gone.ClassName, gone.TextContent).Should().Be((document, "a", "a"));
    }

    [Theory]
    [InlineData(ReadElements.MostBeside - 1, 1)]
    [InlineData(ReadElements.MostBeside, ReadElements.MostBeside + 1)]
    public void Those_beside_too_many_others_stay(int before, int left)
    {
        var document = Parse(string.Concat(Enumerable.Repeat("<i></i>", before)) + "<b></b>");

        new ReadElements().LetGoBefore(document.QuerySelector("b")!);

        document.Body!.ChildNodes.Length.Should().Be(left);
    }

    /// <summary>Each time, from where it was left: one that holds nothing is not where it stops.</summary>
    [Fact]
    public void What_is_in_those_beside_too_many_others_goes()
    {
        var document = Parse(string.Concat(Enumerable.Repeat("<i>a</i><br>", ReadElements.MostBeside)));
        var (body, elements) = (document.Body!, new ReadElements());

        foreach (var place in (int[])[7, 100, 101, 3])
        {
            elements.LetGoBefore(body.Children[place]);
        }

        body.ChildNodes.Length.Should().Be(2 * ReadElements.MostBeside);
        body.QuerySelectorAll("i").Index().Where(static one => one.Item.HasChildNodes).Select(static one => one.Index).First().Should().Be(51);
    }

    /// <summary>The footer of a table, which may be written before rows laid out first.</summary>
    [Fact]
    public void One_that_is_before_those_gone_through_takes_nothing_out()
    {
        var document = Parse($"<b></b>{string.Concat(Enumerable.Repeat("<i>a</i>", ReadElements.MostBeside))}<u></u><s>a</s>");
        var elements = new ReadElements();

        elements.LetGoBefore(document.QuerySelector("u")!);
        elements.LetGoBefore(document.QuerySelector("b")!);

        document.Body!.TextContent.Should().Be("a");
        document.QuerySelector("s")!.HasChildNodes.Should().BeTrue();
    }

    [Theory]
    [InlineData(ReadElements.MostAround - 1, false)]
    [InlineData(ReadElements.MostAround, true)]
    public void Those_too_far_around_stay(int depth, bool isLeft)
    {
        var document = Parse("<i></i>" + string.Concat(Enumerable.Repeat("<div>", depth)) + "<b></b>");

        new ReadElements().LetGoBefore(document.QuerySelector("b")!);

        (document.QuerySelector("i") is not null).Should().Be(isLeft);
    }

    private static IHtmlDocument Parse(string html) => new HtmlParser().ParseDocument(html);
}
