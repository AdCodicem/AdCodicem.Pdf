namespace AdCodicem.Pdf.Html.Tests;

/// <summary>What a page shows of a text that floats are beside, and of what moves from its line: from its top left, in points, which are three quarters of a pixel.</summary>
public class RenderedFloatTests
{
    private const string Start = "<!DOCTYPE html><style>@page { size: 400px 400px; margin: 0 } body { margin: 0; font: 20px/40px 'Liberation Mono' } p { margin: 0 } i { background: lime; font-style: normal } .box { width: 80px; height: 60px }</style>";

    [Theory]
    [InlineData("<i class=box style='float: left'></i>", 80, 0)]
    [InlineData("<i class=box style='float: right'></i>", 0, 320)]
    public async Task A_text_is_beside_a_float_then_under_it(string box, double left, double at)
    {
        var rendered = await Rendered.Of($"{Start}<p>{box}{string.Concat(Enumerable.Repeat("words ", 15))}");

        rendered.Result.Report.IsEmpty.Should().BeTrue();
        rendered.Lines().Select(static line => line.TrimEnd()).Should().Equal("words words words words", "words words words words", "words words words words words", "words words");
        rendered.Shown().Select(static text => text.X).Should().Equal(left * 0.75, left * 0.75, 0, 0);
        rendered.Content().Should().Contain($"{at * 0.75:0.##} 255 60 45 re");
    }

    [Fact]
    public async Task A_float_met_in_a_paragraph_is_beside_the_line_it_is_in_or_under_it()
    {
        var rendered = await Rendered.Of($"{Start}<p>one <i class=box style='float: left'></i>two<br>{new string('x', 30)} <i class=box style='float: left'></i>three");

        rendered.Shown().Select(static text => (text.Text.TrimEnd(), text.X, Math.Round(300 - text.Y))).Should().Equal(("one", 60, 19), ("two", 96, 19), (new string('x', 30), 0, 64), ("three", 60, 94));
        rendered.Content().Should().Contain("0 255 60 45 re").And.Contain("0 180 60 45 re");
    }

    [Fact]
    public async Task A_positioned_box_in_a_span_is_where_it_would_be_in_the_line()
    {
        var rendered = await Rendered.Of($"{Start}<p>one <span>two<i class=box style='position: absolute'></i></span> three");

        rendered.Lines().Select(static line => line.TrimEnd()).Should().Equal("one two three");
        rendered.Content().Should().Contain("63 255 60 45 re");
    }

    [Fact]
    public async Task A_note_mark_that_moves_is_over_the_line_and_moves_nothing_else()
    {
        const string Mark = "<sup style='font-size: 75%; line-height: 0; position: relative; vertical-align: baseline{0}'>1</sup>";

        var still = (await Rendered.Of($"{Start}<p>text{Mark.Replace("{0}", string.Empty, StringComparison.Ordinal)} text<p>next")).Shown();
        var moved = (await Rendered.Of($"{Start}<p>text{Mark.Replace("{0}", "; top: -.5em", StringComparison.Ordinal)} text<p>next")).Shown();

        // Half of 15 pixels; what is positioned is drawn last.
        moved.OrderBy(static text => text.X).ThenByDescending(static text => text.Y).Select(static text => (text.Text, text.X, text.Y - (text.Text == "1" ? 5.625 : 0)))
            .Should().Equal(still.OrderBy(static text => text.X).ThenByDescending(static text => text.Y).Select(static text => (text.Text, text.X, text.Y)), static (one, other) =>
                one.Text == other.Text && Math.Abs(one.X - other.X) < 0.01 && Math.Abs(one.Item3 - other.Y) < 0.01);
    }
}
