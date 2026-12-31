using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <see cref="ShapeSource"/> gives of the shapes a file has, to draw them where they have no appearance.</summary>
public sealed class ShapeSourceTests
{
    private const string Rect = "/Rect [10 20 110 80]";

    [Fact]
    public void A_shape_written_is_read_as_it_was_drawn()
    {
        PdfPoint[] points = [new(20, 20), new(80, 20), new(50, 70)];
        var yellow = new PdfRgbColor(1, 1, 0);
        var area = new PdfRectangle(10, 20, 110, 80);

        foreach (var shape in (PdfShape[])[
            PdfSquare.In(area, square => square.Outlined(2).Dashed(4, 2).Filled(yellow)),
            PdfSquare.In(area, square => square.Outlined(70)),
            PdfCircle.In(area, circle => circle.Colored(new PdfCmykColor(1, 0, 0, 0))),
            PdfLine.Between(points[0], points[1], line => line.StartingIn(PdfLineEnding.Circle).EndingIn(PdfLineEnding.Slash).WithLeaders(-12)),
            PdfPolygon.Through(points, polygon => polygon.Filled(new PdfGrayColor(0.5))),
            PdfPolyline.Through(points, line => line.EndingIn(PdfLineEnding.ClosedArrow)),
            PdfInk.Along([points, [new(1, 1)]], ink => ink.Outlined(3))])
        {
            using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of([""]));
            var entries = (PdfDictionary)document.GetObject(new PdfAnnotator().Add(document, (PdfPageIndex)0, shape).Id!.Value);
            var source = ShapeSource.Read(entries, new AnnotationValues(document, AnnotationUse.Edited))!;

            Drawn(source).Should().Be(Encoding.Latin1.GetString(entries.GetDictionary(PdfName.Get("AP"))!.GetStream(PdfName.Get("N"))!.Decode().Span));
            source.IsApproximated.Should().BeFalse();
            source.Caption.Should().BeNull();
        }
    }

    /// <summary>What a thousand annotations share is read for the first alone, however few objects its own list has.</summary>
    [Theory]
    [InlineData("/Subtype /Ink /InkList 31 0 R", "[[10 20 110 80]]")]
    [InlineData("/Subtype /Ink /InkList 31 0 R", "[32 0 R]")]
    [InlineData("/Subtype /Polygon /Vertices 31 0 R", null)]
    [InlineData("/Subtype /Square /BS << /S /D /D 31 0 R >>", null)]
    [InlineData("/Subtype /Square /BS 31 0 R", "<< /S /D /D [4 2] >>")]
    [InlineData("/Subtype /Square /Border 31 0 R", "[0 0 1 [4 2]]")]
    public void What_annotations_share_is_read_once(string entries, string? shared)
    {
        using var document = (PdfDocument)new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 0 /Kids [] >>")
            .WithObject(30, $"<< {entries} {Rect} >>")
            .WithObject(31, shared ?? $"[{string.Join(' ', Enumerable.Range(1, 1024))}]")
            .WithObject(32, "[10 20 110 80]")
            .BuildClassic(1));
        var values = new AnnotationValues(document, AnnotationUse.Edited);

        var annotation = (PdfDictionary)document.GetObject(new PdfObjectId(30, 0));

        var (first, second) = (ShapeSource.Read(annotation, values)!, ShapeSource.Read(annotation, values)!);

        (first.Pen.Dashes.Count > 0 || first.Figure is not ShapeFigure.Square).Should().BeTrue();
        (first.Figure switch
        {
            ShapeFigure.Ink ink => ReferenceEquals(ink.Strokes, ((ShapeFigure.Ink)second.Figure).Strokes),
            ShapeFigure.Polygon polygon => ReferenceEquals(polygon.Points, ((ShapeFigure.Polygon)second.Figure).Points),
            _ => ReferenceEquals(first.Pen.Dashes, second.Pen.Dashes),
        }).Should().BeTrue();
    }

    /// <summary>Its rectangle is to be made anew, from its caption too, which is measured by what draws it.</summary>
    [Fact]
    public void A_level_line_whose_rectangle_is_flat_has_no_area_of_its_own()
    {
        var line = Read("/Subtype /Line /Rect [100 100 300 100] /L [100 100 300 100] /Cap true /Contents (Width)")!;

        (line.Area, line.Caption).Should().Be((null, "Width"));
        Read("/Subtype /Line /Rect [100 100 300 100.00001] /L [100 100 300 100]")!.Area.Should().BeNull();
        Read("/Subtype /Circle /Rect [100 100 300 100.00001]").Should().BeNull();
        Read("/Subtype /Square /Rect [100 100 100.00001 300]").Should().BeNull();
    }

    [Fact]
    public void Points_a_file_leaves_a_hair_apart_are_one()
    {
        Read($"/Subtype /Line {Rect} /L [5 5 5 5.0000000000001]").Should().BeNull();
        Drawn(Read($"/Subtype /PolyLine {Rect} /Vertices [0 0 100 0 100 0.0000000000001] /LE [/None /OpenArrow]")!).Should().EndWith("92 4.6188 m\n100 0 l\n92 -4.6188 l\nS\n");
    }

    [Fact]
    public void What_a_shape_leaves_out_has_its_value()
    {
        Drawn(Read($"/Subtype /Square {Rect}")!).Should().Be("0 G\n1 w\n10.5 20.5 99 59 re\nS\n");
        Drawn(Read($"/Subtype /Square {Rect} /C []")!).Should().Be("10.5 20.5 99 59 re\nn\n", "a color of no component is none");
        Drawn(Read($"/Subtype /Square {Rect} /C [] /IC [1]")!).Should().Contain("re\nf\n");
        Drawn(Read($"/Subtype /Square {Rect} /BS << /W 0 >> /IC [1]")!).Should().NotContain("RG").And.Contain("10 20 100 60 re\nf\n");
        Drawn(Read($"/Subtype /Line {Rect} /C [] /L [10 20 110 80]")!).Should().BeEmpty();
        Drawn(Read($"/Subtype /PolyLine {Rect} /BS << /W 0 >> /Vertices [10 20 110 80] /LE [/Square /Square] /IC [1]")!).Should().NotContain(" m\n");
        Drawn(Read($"/Subtype /Ink {Rect} /BS << /W 0 >> /InkList [[10 20 110 80]] /IC [1]")!).Should().NotContain(" m\n");
    }

    [Theory]
    [InlineData("/BS << /S /D >>", "[3]0 d")]
    [InlineData("/BS << /S /D /D [4 2] >>", "[4 2]0 d")]
    [InlineData("/BS << /S /D /D [0 2] >>", "[0 2]0 d")]
    [InlineData("/Border [0 0 1 [5]]", "[5]0 d")]
    [InlineData("/BS << /S /S /D [4 2] >>", null)]
    [InlineData("/BS << /S /D /D [] >>", null)]
    [InlineData("/BS << /S /D /D [0 0] >>", null)]
    [InlineData("/BS << /S /D /D [-1 2] >>", null)]
    [InlineData("/BS << /S /D /D [1 /a] >>", null)]
    [InlineData("/BS << /S /D /D [1 1000000000001] >>", null)]
    [InlineData("/Border [0 0 1]", null)]
    [InlineData("/Border [0 0 1 5]", null)]
    [InlineData("/BS << >> /Border [0 0 1 [5]]", null)]
    public void Dashes_are_those_the_file_asks_for_where_they_draw_something(string entries, string? expected)
    {
        var drawn = Drawn(Read($"/Subtype /Square {Rect} {entries}")!);

        _ = expected is null ? drawn.Should().NotContain(" d\n") : drawn.Should().Contain($"\n{expected}\n");
    }

    [Theory]
    [InlineData("", "10.5 20.5 99 59 re")]
    [InlineData("/RD [0.5 0.5 0.5 0.5]", "10.5 20.5 99 59 re")]
    [InlineData("/RD [0 0 0 0]", "10.5 20.5 99 59 re")]
    [InlineData("/RD [5 6 7 8]", "15 26 88 46 re")]
    [InlineData("/RD [5 6 7 8 9]", "10.5 20.5 99 59 re")]
    [InlineData("/RD [50 0 50 0]", "10.5 20.5 99 59 re")]
    [InlineData("/RD [0 30 0 30]", "10.5 20.5 99 59 re")]
    [InlineData("/RD [5 6]", "10.5 20.5 99 59 re")]
    [InlineData("/RD [5 6 7 /a]", "10.5 20.5 99 59 re")]
    [InlineData("/RD [-1000000000001 6 7 8]", "10.5 20.5 99 59 re")]
    public void A_border_is_as_far_within_its_rectangle_as_the_file_says(string entries, string expected)
    {
        Drawn(Read($"/Subtype /Square {Rect} {entries}")!).Should().Contain($"\n{expected}\n");
    }

    [Theory]
    [InlineData("/Subtype /Square /BE << /S /C /I 2 >>", true)]
    [InlineData("/Subtype /Square /BE << /S /S >>", false)]
    [InlineData("/Subtype /Square /BS << /S /B >>", true)]
    [InlineData("/Subtype /Square /BS << /S /D >>", false)]
    [InlineData("/Subtype /Line /L [10 20 110 80] /Cap true /Contents (a) /CO [1 1]", true)]
    [InlineData("/Subtype /Line /L [10 20 110 80] /Cap true /Contents (a)", false)]
    [InlineData("/Subtype /Line /L [10 20 110 80] /Contents (a) /CO [1 1]", false)]
    public void What_is_not_drawn_as_the_file_asks_is_said(string entries, bool expected)
    {
        Read($"{Rect} {entries}")!.IsApproximated.Should().Be(expected);
    }

    [Theory]
    [InlineData("/Subtype /Line /L [10 20 110 80] /Cap true /Contents (12 m)", "12 m")]
    [InlineData("/Subtype /Line /L [10 20 110 80] /Cap true /Contents ()", null)]
    [InlineData("/Subtype /Line /L [10 20 110 80] /Cap true /Contents ( )", null)]
    [InlineData("/Subtype /Line /L [10 20 110 80] /Cap true", null)]
    [InlineData("/Subtype /Line /L [10 20 110 80] /Contents (12 m)", null)]
    [InlineData("/Subtype /Square /Cap true /Contents (12 m)", null)]
    public void What_a_line_says_is_written_along_it_where_the_file_asks(string entries, string? expected)
    {
        Read($"{Rect} {entries}")!.Caption.Should().Be(expected);
    }

    [Fact]
    public void Lines_that_lead_to_a_line_are_as_long_as_the_file_says()
    {
        Drawn(Read($"/Subtype /Line {Rect} /L [20 50 120 50] /LL 10 /LLE 4 /LLO 2")!)
            .Should().Contain("\n20 52 m\n20 66 l\n120 52 m\n120 66 l\n20 62 m\n120 62 l\nS\n");
        Drawn(Read($"/Subtype /Line {Rect} /L [20 50 120 50] /LL -10 /LLE 4 /LLO 2")!)
            .Should().Contain("\n20 48 m\n20 34 l\n120 48 m\n120 34 l\n20 38 m\n120 38 l\nS\n");
        Drawn(Read($"/Subtype /Line {Rect} /L [20 50 120 50] /LL 1000000000001 /LLE -4 /LLO -2")!).Should().EndWith("\n20 50 m\n120 50 l\nS\n");
        Drawn(Read($"/Subtype /Line {Rect} /L [20 50 120 50] /LL 10 /LLE -4 /LLO -2")!).Should().Contain("\n20 50 m\n20 60.5 l\n");
    }

    [Theory]
    [InlineData("/Subtype /Square")]
    [InlineData("/Subtype /Square /Rect [0 0 1]")]
    [InlineData("/Subtype /Square /Rect [0 0 0 9]")]
    [InlineData("/Subtype /Square /Rect [0 0 1000000000001 9]")]
    [InlineData("/Subtype /Square /Rect [0 -1000000000001 9 9]")]
    [InlineData("/Subtype /Square /Rect [0 0 9 9] /BS << /W 1000000000001 >>")]
    [InlineData("/Subtype /Highlight /Rect [0 0 9 9]")]
    [InlineData("/Rect [0 0 9 9]")]
    [InlineData("/Subtype /Line /Rect [0 0 9 9]")]
    [InlineData("/Subtype /Line /Rect [0 0 9 9] /L [1 1]")]
    [InlineData("/Subtype /Line /Rect [0 0 9 9] /L [1 1 1 1]")]
    [InlineData("/Subtype /Line /Rect [0 0 9 9] /L [1 1 2 2 3 3]")]
    [InlineData("/Subtype /Line /Rect [0 0 9 9] /L [1 1 2 1000000000001]")]
    [InlineData("/Subtype /Polygon /Rect [0 0 9 9]")]
    [InlineData("/Subtype /Polygon /Rect [0 0 9 9] /Vertices [1 1 1 1]")]
    [InlineData("/Subtype /PolyLine /Rect [0 0 9 9] /Vertices [1 1 1000000000001 1]")]
    [InlineData("/Subtype /Ink /Rect [0 0 9 9]")]
    [InlineData("/Subtype /Ink /Rect [0 0 9 9] /InkList [[] 3 [1000000000001 1]]")]
    public void A_shape_that_lies_nowhere_is_not_drawn(string entries)
    {
        Read(entries).Should().BeNull();
    }

    [Fact]
    public void A_stroke_named_many_times_is_drawn_once()
    {
        var names = string.Concat(Enumerable.Repeat(" 31 0 R", 10_000));

        Drawn(Read($"/Subtype /Ink {Rect} /InkList [[1 1 2 2]{names} [3 3]]")!)
            .Should().Be("0 G\n1 w\n1 J\n1 j\n1 1 m\n2 2 l\n5 5 m\n6 6 l\n2.995 3 m\n3.005 3 l\nS\n");
    }

    [Fact]
    public void What_is_as_far_as_a_shape_may_be_is_drawn()
    {
        Drawn(Read("/Subtype /PolyLine /Rect [-1000000000000 -1000000000000 1000000000000 1000000000000] /BS << /W 1000000000000 >> /Vertices [-1000000000000 0 1000000000000 0] /LE [/Diamond /RClosedArrow]")!)
            .Should().NotBeEmpty();
    }

    private static string Drawn(ShapeSource source)
    {
        var form = new PdfFormWriter(source.Area!.Value);
        ShapeDrawing.Draw(form.Content, source.Figure, source.Pen);
        return Encoding.Latin1.GetString(form.Finish().Decode().Span);
    }

    private static ShapeSource? Read(string entries)
    {
        using var document = (PdfDocument)new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 0 /Kids [] >>")
            .WithObject(30, $"<< {entries} >>")
            .WithObject(31, "[5 5 6 6]")
            .BuildClassic(1));
        return ShapeSource.Read((PdfDictionary)document.GetObject(new PdfObjectId(30, 0)), new AnnotationValues(document, AnnotationUse.Edited));
    }
}
