using System.Buffers;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Html.Paint;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Text.Lines;

namespace AdCodicem.Pdf.Html.Tests.Paint;

/// <summary>How many pieces the lines along a text are drawn in, as wide as they are thick and no more than is of use.</summary>
public class DecorationPainterTests
{
    [Theory]
    [InlineData("dotted", 100, 1, "1 J / [0 2]0 d / 1 w / 0.5 -0.5 m / 99.5 -0.5 l / S")]
    [InlineData("dotted", 2048, 0.01, "1 J / [0 1]0 d / 0.01 w / 0.005 -0.005 m / 2047.995 -0.005 l / S")]
    [InlineData("dotted", 1, 4, "1 J / [0 8]0 d / 4 w / 2 -2 m / 2 -2 l / S")]
    [InlineData("dashed", 100, 1, "[3 2]0 d / 1 w / 0 -0.5 m / 100 -0.5 l / S")]
    [InlineData("dashed", 2048, 0.01, "[1 1]0 d / 0.01 w / 0 -0.005 m / 2048 -0.005 l / S")]
    public void A_line_is_in_as_many_pieces_as_its_thickness_has_it_and_2048_at_most(string style, double width, double thickness, string expected) =>
        Drawn(style, width, thickness, mostArcs: 1).Should().Be(expected);

    [Theory]
    [InlineData(40, 2, 1_000, 10)]
    [InlineData(41, 2, 1_000, 11)]
    [InlineData(40, 0.01, 5, 5)]
    public void A_wave_has_an_arc_for_twice_its_thickness_and_no_more_than_it_may(double width, double thickness, int most, int expected) =>
        Drawn("wavy", width, thickness, most).Split(" c ").Should().HaveCount(expected + 1);

    [Theory]
    [InlineData(10, 0, 80)]
    [InlineData(10, 1, 80)]
    [InlineData(10, 2, 40)]
    [InlineData(10, 100, 1)]
    [InlineData(0, 1, 1)]
    public void The_waves_along_a_text_share_eight_arcs_for_each_character(int characters, int waves, int expected)
    {
        var (wave, line) = (LineOf(Keyword.Wavy), LineOf(Keyword.Solid));

        DecorationPainter.ArcsFor(characters, [line, .. Enumerable.Repeat(wave, waves), line]).Should().Be(expected);
    }

    private static TextDecoration LineOf(Keyword style) => new(Keyword.Underline, style, new ColorValue(0, 0, 0), 0, 1);

    private static string Drawn(string style, double width, double thickness, int mostArcs)
    {
        var output = new ArrayBufferWriter<byte>();
        DecorationPainter.Paint(new PdfContentWriter(output), Enum.Parse<Keyword>(style, ignoreCase: true), 0, 0, width, thickness, mostArcs);

        return Encoding.Latin1.GetString(output.WrittenSpan).Trim().Replace("\n", " / ", StringComparison.Ordinal);
    }
}
