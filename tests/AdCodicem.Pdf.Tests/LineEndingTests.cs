using System.Buffers;
using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <see cref="LineEndings"/> draws at the end of a segment.</summary>
public sealed class LineEndingTests
{
    private static readonly PdfPoint Start = new(0, 0);
    private static readonly PdfPoint End = new(100, 0);

    [Theory]
    [InlineData("None", "", 0)]
    [InlineData("Star", "", 0)]
    [InlineData("Square", "94 -6 m|106 -6 l|106 6 l|94 6 l|h|B", 6)]
    [InlineData("Diamond", "94 0 m|100 -6 l|106 0 l|100 6 l|h|B", 6)]
    [InlineData("OpenArrow", "84 9.2376 m|100 0 l|84 -9.2376 l|S", 0)]
    [InlineData("ClosedArrow", "84 9.2376 m|100 0 l|84 -9.2376 l|h|B", 16)]
    [InlineData("ROpenArrow", "116 9.2376 m|100 0 l|116 -9.2376 l|S", 0)]
    [InlineData("RClosedArrow", "116 9.2376 m|100 0 l|116 -9.2376 l|h|B", 0)]
    [InlineData("Butt", "100 6 m|100 -6 l|S", 0)]
    [InlineData("Slash", "103.4641 6 m|96.5359 -6 l|S", 0)]
    public void An_ending_is_drawn_at_the_end_of_the_line(string name, string drawn, double setback)
    {
        var ending = PdfLineEnding.Create(name);

        Drawn(ending, End, Start, 2, fills: true).Should().Be(drawn);
        LineEndings.SetbackOf(ending, 2).Should().Be(setback);
    }

    [Fact]
    public void A_circle_is_centered_on_the_end_of_the_line()
    {
        var drawn = Drawn(PdfLineEnding.Circle, End, Start, 2, fills: true);

        drawn.Should().StartWith("106 0 m|106 3.3137 103.3137 6 100 6 c|").And.EndWith("|h|B");
        Drawn(PdfLineEnding.Circle, End, Start, 2, fills: false).Should().EndWith("|h|S");
        Bounds(PdfLineEnding.Circle, End, Start, 2).Should().Be(new PdfRectangle(93, -7, 107, 7));
    }

    [Fact]
    public void An_ending_nothing_fills_is_stroked()
    {
        Drawn(PdfLineEnding.ClosedArrow, End, Start, 2, fills: false).Should().EndWith("|h|S");
    }

    [Fact]
    public void An_ending_turns_with_the_line_and_a_slash_leans_alike_at_both_ends()
    {
        Drawn(PdfLineEnding.OpenArrow, new PdfPoint(0, 100), Start, 2, fills: false).Should().Be("-9.2376 84 m|0 100 l|9.2376 84 l|S");
        Drawn(PdfLineEnding.Slash, Start, End, 2, fills: false).Should().Be("-3.4641 -6 m|3.4641 6 l|S");
    }

    [Fact]
    public void A_line_thinner_than_a_point_or_that_goes_nowhere_has_an_ending_all_the_same()
    {
        Drawn(PdfLineEnding.Butt, End, Start, 0.25, fills: false).Should().Be("100 3 m|100 -3 l|S");
        Drawn(PdfLineEnding.Butt, End, End, 1, fills: false).Should().Be("100 3 m|100 -3 l|S");
    }

    [Theory]
    [InlineData("Square", 93, -7, 107, 7)]
    [InlineData("Diamond", 92.58579, -7.41421, 107.41421, 7.41421)]
    [InlineData("OpenArrow", 83, -10.2376, 102, 10.2376)]
    [InlineData("ClosedArrow", 83, -10.9697, 102, 10.9697)]
    [InlineData("RClosedArrow", 98, -10.9697, 117, 10.9697)]
    [InlineData("Butt", 99, -7, 101, 7)]
    public void The_bounds_of_an_ending_hold_its_strokes_and_the_tips_of_its_joins(string name, double left, double bottom, double right, double top)
    {
        var bounds = Bounds(PdfLineEnding.Create(name), End, Start, 2);

        bounds.Left.Should().BeApproximately(left, 0.0001);
        bounds.Bottom.Should().BeApproximately(bottom, 0.0001);
        bounds.Right.Should().BeApproximately(right, 0.0001);
        bounds.Top.Should().BeApproximately(top, 0.0001);
    }

    [Fact]
    public void A_line_without_an_ending_adds_nothing_to_its_bounds()
    {
        var bounds = new DrawnBounds();
        bounds.Include(End, 1);
        LineEndings.Include(ref bounds, PdfLineEnding.None, End, Start, 2);

        bounds.ToRectangle().Should().Be(new PdfRectangle(99, -1, 101, 1));
    }

    private static PdfRectangle Bounds(PdfLineEnding ending, PdfPoint tip, PdfPoint from, double width)
    {
        var bounds = new DrawnBounds();
        LineEndings.Include(ref bounds, ending, tip, from, width);
        return bounds.ToRectangle();
    }

    private static string Drawn(PdfLineEnding ending, PdfPoint tip, PdfPoint from, double width, bool fills)
    {
        var output = new ArrayBufferWriter<byte>();
        var content = new PdfContentWriter(output);
        LineEndings.Draw(content, ending, tip, from, width, fills);
        _ = content.Finish();
        return Encoding.ASCII.GetString(output.WrittenSpan).Trim().Replace('\n', '|');
    }
}
