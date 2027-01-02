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

        ReadElements.LetGoBefore(document.GetElementById("x")!);

        document.DocumentElement.OuterHtml.Should().Be("<html><body><div><p id=\"x\"><i>d</i></p><p>e</p></div><p>f</p></body></html>");
    }

    [Fact]
    public void What_went_still_says_what_document_it_is_of_and_what_it_has()
    {
        var document = Parse("<p class=a>a</p><p id=x>b</p>");
        var gone = document.QuerySelector("p")!;

        ReadElements.LetGoBefore(document.GetElementById("x")!);

        gone.Parent.Should().BeNull();
        (gone.Owner, gone.ClassName, gone.TextContent).Should().Be((document, "a", "a"));
    }

    [Theory]
    [InlineData(ReadElements.MostBeside - 1, 1)]
    [InlineData(ReadElements.MostBeside, ReadElements.MostBeside + 1)]
    public void Those_beside_too_many_others_stay(int before, int left)
    {
        var document = Parse(string.Concat(Enumerable.Repeat("<i></i>", before)) + "<b></b>");

        ReadElements.LetGoBefore(document.QuerySelector("b")!);

        document.Body!.ChildNodes.Length.Should().Be(left);
    }

    [Theory]
    [InlineData(ReadElements.MostAround - 1, false)]
    [InlineData(ReadElements.MostAround, true)]
    public void Those_too_far_around_stay(int depth, bool isLeft)
    {
        var document = Parse("<i></i>" + string.Concat(Enumerable.Repeat("<div>", depth)) + "<b></b>");

        ReadElements.LetGoBefore(document.QuerySelector("b")!);

        (document.QuerySelector("i") is not null).Should().Be(isLeft);
    }

    private static IHtmlDocument Parse(string html) => new HtmlParser().ParseDocument(html);
}
