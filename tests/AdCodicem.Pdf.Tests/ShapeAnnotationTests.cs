using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.ValueObjects;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>The shapes <see cref="PdfAnnotator"/> writes: rectangles, ellipses, lines, polygons, polylines and freehand strokes.</summary>
public sealed class ShapeAnnotationTests
{
    private static readonly PdfRectangle Area = new(20, 30, 120, 90);
    private static readonly PdfColor Yellow = new PdfRgbColor(1, 1, 0);
    private static readonly PdfAnnotator Annotator = new();

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void Shapes_added_are_read_back_from_what_the_document_saves(PdfSaveMode mode)
    {
        PdfPoint[] points = [new(20, 20), new(80, 20), new(50, 70)];
        PdfPoint[][] strokes = [[new(20, 20), new(30, 40.5)], [new(60, 60)]];
        using var document = Open();

        foreach (var shape in (PdfShape[])[
            PdfSquare.In(Area, square => square.Outlined(2).Dashed(4, 2).Filled(Yellow)),
            PdfCircle.In(Area),
            PdfLine.Between(points[0], points[1], line => line.StartingIn(PdfLineEnding.Circle).EndingIn(PdfLineEnding.OpenArrow).Captioned("60").WithLeaders(12)),
            PdfPolygon.Through(points, polygon => polygon.Filled(Yellow)),
            PdfPolyline.Through(points, polyline => polyline.EndingIn(PdfLineEnding.ClosedArrow)),
            PdfInk.Along(strokes, ink => ink.Outlined(3))])
        {
            _ = Annotator.Add(document, (PdfPageIndex)0, shape);
        }

        var (written, _) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            var read = written.Annotations.ToList();
            read.Should().HaveCount(6).And.OnlyContain(annotation => annotation.HasAppearance && annotation.Color == new PdfRgbColor(1, 0, 0));
            read[0].Should().BeOfType<PdfSquareAnnotation>().Which.Should().Match<PdfSquareAnnotation>(square => square.Area == Area && square.LineWidth == 2 && square.Fill == Yellow);
            read[1].Should().BeOfType<PdfCircleAnnotation>().Which.Should().Match<PdfCircleAnnotation>(circle => circle.Area == Area && circle.LineWidth == 1 && circle.Fill == null);
            read[2].Should().BeOfType<PdfLineAnnotation>().Which.Should().Match<PdfLineAnnotation>(line => line.Ends!.StartEnding == PdfLineEnding.Circle
                && line.Ends.EndEnding == PdfLineEnding.OpenArrow && line.IsCaptioned && line.Contents == "60" && line.LeaderLength == 12);
            read[2].Should().BeOfType<PdfLineAnnotation>().Which.Ends.Should().Match<PdfLineEnds>(ends => ends.Start == points[0] && ends.End == points[1]);
            read[3].Should().BeOfType<PdfPolygonAnnotation>().Which.Should().Match<PdfPolygonAnnotation>(polygon => polygon.Fill == Yellow).And.Subject
                .As<PdfPolygonAnnotation>().Points.Should().Equal(points);
            read[4].Should().BeOfType<PdfPolylineAnnotation>().Which.Should().Match<PdfPolylineAnnotation>(line => line.StartEnding == PdfLineEnding.None && line.EndEnding == PdfLineEnding.ClosedArrow)
                .And.Subject.As<PdfPolylineAnnotation>().Points.Should().Equal(points);
            read[5].Should().BeOfType<PdfInkAnnotation>().Which.Strokes.Should().BeEquivalentTo(strokes, options => options.WithStrictOrdering());
        }
    }

    [Fact]
    public void A_rectangle_is_drawn_within_its_area_by_half_its_line()
    {
        Drawn(PdfSquare.In(Area)).Should().Be("1 0 0 RG|1 w|20.5 30.5 99 59 re|S");
        Drawn(PdfSquare.In(Area, square => square.Outlined(4).Dashed(6, 3).Filled(Yellow))).Should().Be("1 1 0 rg|1 0 0 RG|4 w|[6 3]0 d|22 32 96 56 re|B");
    }

    [Fact]
    public void A_line_as_thick_as_its_rectangle_covers_it()
    {
        Drawn(PdfSquare.In(Area, square => square.Outlined(80))).Should().EndWith("|80 w|60 59.7 20 0.6 re|S");
    }

    [Fact]
    public void An_ellipse_is_four_curves_within_its_area()
    {
        var drawn = Drawn(PdfCircle.In(new PdfRectangle(0, 0, 21, 11)));

        drawn.Should().StartWith("1 0 0 RG|1 w|20.5 5.5 m|20.5 8.2614 16.0228 10.5 10.5 10.5 c|").And.EndWith("|h|S");
        drawn.Split('|').Count(line => line.EndsWith(" c", StringComparison.Ordinal)).Should().Be(4);
    }

    [Fact]
    public void What_a_shape_is_drawn_with_is_said_by_its_entries()
    {
        var entries = Entries(PdfSquare.In(Area, square => square.Outlined(2.5).Dashed(4, 2).Filled(Yellow)));

        var border = entries.GetDictionary(ShapeKeys.BS)!;
        border.GetNumber(ShapeKeys.W).Should().Be(2.5);
        border.GetName(ShapeKeys.S)!.Value.Should().Be("D");
        border.GetArray(ShapeKeys.D)!.Select(length => length.AsNumber()).Should().Equal(4, 2);
        entries.GetArray(ShapeKeys.IC)!.Count.Should().Be(3);
        entries.GetArray(ShapeKeys.RD)!.Select(side => side.AsNumber()).Should().Equal(1.25, 1.25, 1.25, 1.25);
        Entries(PdfCircle.In(Area, circle => circle.Outlined(60))).ContainsKey(ShapeKeys.RD).Should().BeFalse("the two sides of a distance leave some of the rectangle");
        Entries(PdfSquare.In(Area)).GetDictionary(ShapeKeys.BS)!.GetName(ShapeKeys.S)!.Value.Should().Be("S");
        Entries(PdfLine.Between(new(0, 0), new(9, 9))).Keys.Should().NotContain([ShapeKeys.LE, ShapeKeys.LL, ShapeKeys.Cap, ShapeKeys.CP, ShapeKeys.IC]);
    }

    [Fact]
    public void The_rectangle_of_a_line_holds_its_endings()
    {
        Added(PdfLine.Between(new(20, 50), new(120, 50), line => line.Outlined(2))).Area.Should().Be(new PdfRectangle(19, 49, 121, 51));

        var area = Added(PdfLine.Between(new(20, 50), new(120, 50), line => line.Outlined(2).StartingIn(PdfLineEnding.Square).EndingIn(PdfLineEnding.ClosedArrowReversed))).Area!.Value;
        area.Left.Should().BeApproximately(13, 0.001);
        area.Right.Should().BeApproximately(137, 0.001);
        area.Top.Should().BeApproximately(60.9697, 0.001);
    }

    [Fact]
    public void A_line_stops_where_its_closed_endings_start()
    {
        Drawn(PdfLine.Between(new(0, 0), new(100, 0), line => line.StartingIn(PdfLineEnding.Square).EndingIn(PdfLineEnding.ClosedArrow).Filled(Yellow)))
            .Should().StartWith("1 1 0 rg|1 0 0 RG|1 w|3 0 m|92 0 l|S|").And.Subject.Split('|').Count(line => line == "B").Should().Be(2);
        Drawn(PdfLine.Between(new(0, 0), new(5, 0), line => line.StartingIn(PdfLineEnding.Square).EndingIn(PdfLineEnding.Square)))
            .Split('|').Count(line => line == "S").Should().Be(2, "nothing is left of the line between its endings");
    }

    [Fact]
    public void An_ending_of_a_dashed_line_is_not_dashed()
    {
        Drawn(PdfLine.Between(new(0, 0), new(100, 0), line => line.Dashed(4, 2).EndingIn(PdfLineEnding.Butt)))
            .Should().Be("1 0 0 RG|1 w|[4 2]0 d|0 0 m|100 0 l|S|[]0 d|100 3 m|100 -3 l|S");
    }

    [Theory]
    [InlineData(12, 62.5)]
    [InlineData(-12, 37.5)]
    public void Lines_lead_from_the_points_to_a_line_drawn_apart(double length, double farthest)
    {
        var drawn = Drawn(PdfLine.Between(new(20, 50), new(120, 50), line => line.WithLeaders(length)));

        drawn.Should().Be(FormattableString.Invariant($"1 0 0 RG|1 w|20 50 m|20 {farthest} l|120 50 m|120 {farthest} l|20 {50 + length} m|120 {50 + length} l|S"));
        Added(PdfLine.Between(new(20, 50), new(120, 50), line => line.WithLeaders(length))).Area.Should().Be(
            length > 0 ? new PdfRectangle(19.5, 49.5, 120.5, 63) : new PdfRectangle(19.5, 37, 120.5, 50.5));
    }

    [Fact]
    public void A_caption_is_written_in_the_line_where_it_leaves_it_room_and_above_it_otherwise()
    {
        var (roomy, roomyDrawn) = Captioned(PdfLine.Between(new(20, 50), new(180, 50), line => line.Captioned("Width")));
        var (tight, tightDrawn) = Captioned(PdfLine.Between(new(20, 50), new(40, 50), line => line.Captioned("Width")));

        roomyDrawn.Should().Contain("1 0 0 1 100 50 cm").And.Contain(" -3.15 Td");
        roomyDrawn.Split('\n').Count(line => line.EndsWith(" l", StringComparison.Ordinal)).Should().Be(2, "the line stops on both sides of its caption");
        roomy.ContainsKey(ShapeKeys.CP).Should().BeFalse();
        tightDrawn.Should().Contain("1 0 0 1 30 50 cm").And.Contain(" 3.65 Td").And.Contain("20 50 m\n40 50 l");
        tight.GetName(ShapeKeys.CP)!.Value.Should().Be("Top");
    }

    [Theory]
    [InlineData(100, 110, 12, true)]
    [InlineData(100, 110, -12, false)]
    [InlineData(110, 100, 12, false)]
    [InlineData(110, 100, -12, true)]
    [InlineData(100, 134, 12, true)]
    [InlineData(100, 134, -12, true)]
    [InlineData(100, 110, 0, true)]
    public void The_lines_that_lead_to_a_short_one_do_not_strike_its_caption(double from, double to, double leaders, bool isAbove)
    {
        var line = PdfLine.Between(new(from, 50), new(to, 50), line => line.Captioned("Width"));
        line = leaders == 0 ? line : line.ToBuilder().WithLeaders(leaders).Build();

        var (entries, drawn) = Captioned(line);

        // The line is 12 points above what it measures or under it, and its caption beyond.
        var at = 50 + (from < to ? leaders : -leaders);
        var baseline = double.Parse(Regex.Match(drawn, @"[-\d.]+ ([-\d.]+) Td").Groups[1].Value, CultureInfo.InvariantCulture);
        baseline.Should().BeInRange(isAbove ? 3 : -11, isAbove ? 6 : -9);
        var area = entries.GetArray(PdfName.Get("Rect"))!;
        (isAbove ? area[3].AsNumber()!.Value - at : at - area[1].AsNumber()!.Value).Should().BeInRange(12, 16, "the caption is held");
    }

    [Fact]
    public void The_endings_of_a_captioned_line_are_filled()
    {
        Captioned(PdfLine.Between(new(20, 50), new(180, 50), line => line.EndingIn(PdfLineEnding.ClosedArrow).Filled(Yellow).Captioned("Width")))
            .Drawn.Should().StartWith("1 1 0 rg\n").And.Contain("\nB\n");
    }

    [Fact]
    public void The_bounds_of_a_rectangle_and_of_an_ellipse_hold_their_line()
    {
        var path = new PdfRectangle(10, 20, 30, 60);

        ShapeDrawing.BoundsOf(new ShapeFigure.Square(path), 4).Should().Be(new PdfRectangle(8, 18, 32, 62));
        ShapeDrawing.BoundsOf(new ShapeFigure.Circle(path), 4).Should().Be(new PdfRectangle(8, 18, 32, 62));
    }

    [Fact]
    public void A_caption_reads_upright_whichever_way_the_line_goes()
    {
        Captioned(PdfLine.Between(new(180, 50), new(20, 50), line => line.Captioned("Width"))).Drawn.Should().Contain("1 0 0 1 100 50 cm");
        Captioned(PdfLine.Between(new(50, 180), new(50, 20), line => line.Captioned("Width"))).Drawn.Should().Contain("0 1 -1 0 50 100 cm");
    }

    /// <summary>The lines go right, left, up, down, and aslant: whatever the page's rotation, the text goes right as shown, or up where it stands on end.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void A_caption_reads_upright_and_stands_above_its_line_as_the_page_is_shown(int rotation)
    {
        foreach (var (x, y) in (ReadOnlySpan<(double, double)>)[(1, 0), (-1, 0), (0, 1), (0, -1), (3, 4), (-3, 4), (3, -4), (-3, -4)])
        {
            var line = PdfLine.Between(new(100, 150), new(100 + (4 * x), 150 + (4 * y)), line => line.Captioned("Width"));

            var (entries, drawn) = Captioned(line, $"/Rotate {rotation}");

            var turn = Regex.Match(drawn, @"([-\d.]+) ([-\d.]+) ([-\d.]+) ([-\d.]+) [-\d.]+ [-\d.]+ cm").Groups;
            var shown = PageMatrix.Turn(rotation / 90).Apply(Number(turn[1]), Number(turn[2]));
            (shown.X > 0 || (shown.X == 0 && shown.Y > 0)).Should().BeTrue($"{(x, y)} is read from left to right, or from below, not {shown}");
            (Number(turn[3]), Number(turn[4])).Should().Be((-Number(turn[2]), Number(turn[1])), "it is turned, not mirrored");
            Number(Regex.Match(drawn, @"[-\d.]+ ([-\d.]+) Td").Groups[1]).Should().BeInRange(3, 6, "what is over the text's own line is over it as shown");

            // The rectangle holds the text on that side, and nothing but the line's own width on the other.
            var middle = new PdfPoint(100 + (2 * x), 150 + (2 * y));
            var above = PageMatrix.Turn((4 - (rotation / 90)) % 4).Apply(-shown.Y, shown.X);
            var area = AnnotationReader.PointsOf(entries.GetArray(PdfName.Get("Rect")))!;
            (above.X > 0 ? area[1].X - middle.X : middle.X - area[0].X).Should().BeGreaterThan(Math.Abs(above.X) * 12);
            (above.Y > 0 ? area[1].Y - middle.Y : middle.Y - area[0].Y).Should().BeGreaterThan(Math.Abs(above.Y) * 12);
        }

        static double Number(Group group) => double.Parse(group.Value, CultureInfo.InvariantCulture);
    }

    /// <summary>The leaders come from the left of the line, from its start to its end, however it is shown: the caption is past the side they do not come from.</summary>
    [Theory]
    [InlineData(0, 12, true)]
    [InlineData(0, -12, false)]
    [InlineData(90, 12, true)]
    [InlineData(180, 12, false)]
    [InlineData(180, -12, true)]
    [InlineData(270, 12, false)]
    public void The_caption_of_a_line_too_short_for_it_is_past_its_leaders_on_every_rotation(int rotation, double leaders, bool isAbove)
    {
        var end = rotation is 90 or 270 ? new PdfPoint(100, 160) : new PdfPoint(110, 150);

        var (_, drawn) = Captioned(PdfLine.Between(new(100, 150), end, line => line.WithLeaders(leaders).Captioned("Width")), $"/Rotate {rotation}");

        var baseline = double.Parse(Regex.Match(drawn, @"[-\d.]+ ([-\d.]+) Td").Groups[1].Value, CultureInfo.InvariantCulture);
        baseline.Should().BeInRange(isAbove ? 3 : -11, isAbove ? 6 : -9);
    }

    [Fact]
    public void The_rectangle_of_a_line_holds_its_caption()
    {
        var area = Added(PdfLine.Between(new(20, 50), new(180, 50), line => line.Captioned("Width"))).Area!.Value;
        var above = Added(PdfLine.Between(new(100, 50), new(110, 50), line => line.Captioned("Width"))).Area!.Value;

        area.Should().Match<PdfRectangle>(rectangle => rectangle.Bottom < 45 && rectangle.Top > 55 && rectangle.Left == 19.5 && rectangle.Right == 180.5);
        above.Should().Match<PdfRectangle>(rectangle => rectangle.Left < 95 && rectangle.Right > 115 && rectangle.Top > 60 && rectangle.Bottom == 49.5);
    }

    [Fact]
    public void A_caption_is_what_the_annotation_says()
    {
        var line = PdfLine.Between(new(0, 0), new(9, 9), builder => builder.Captioned("12 m"));

        line.Contents.Should().Be("12 m");
        line.IsCaptioned.Should().BeTrue();
        PdfLine.Between(new(0, 0), new(9, 9), builder => builder.Captioned("12 m").Saying("13 m")).Should().Be(line with { Contents = "13 m" });
        PdfLine.Between(new(0, 0), new(9, 9), builder => builder.Saying("13 m").Captioned("12 m")).Should().Be(line);
        (line with { IsCaptioned = false }).Should().Be(PdfLine.Between(new(0, 0), new(9, 9)) with { Contents = "12 m" });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n")]
    public void Nothing_is_written_along_a_line_that_says_nothing(string? contents)
    {
        var line = PdfLine.Between(new(0, 0), new(90, 9)) with { IsCaptioned = true, Contents = contents };

        Drawn(line).Should().Be(Drawn(PdfLine.Between(new(0, 0), new(90, 9))));
        Entries(line).ContainsKey(ShapeKeys.Cap).Should().BeFalse();
    }

    /// <summary>What a computation leaves a hair apart is one point where it is written, which is where a viewer joins the lines.</summary>
    [Fact]
    public void Points_written_alike_are_one_corner()
    {
        const double Hair = 1e-13;
        PdfPoint[] tip = [new(100, 200), new(90, 100), new(110, 100)];

        Added(PdfPolygon.Through([.. tip, new(100 + Hair, 200)], polygon => polygon.Outlined(6))).Area
            .Should().Be(Added(PdfPolygon.Through(tip, polygon => polygon.Outlined(6))).Area);
        Drawn(PdfPolyline.Through([new(0, 0), new(100, 0), new(100, Hair)], line => line.EndingIn(PdfLineEnding.OpenArrow)))
            .Should().EndWith("|92 4.6188 m|100 0 l|92 -4.6188 l|S");
        Entries(PdfPolygon.Through([.. tip, new(100 + Hair, 200)])).GetArray(ShapeKeys.Vertices)![6].AsNumber().Should().Be(100);
        FluentActions.Invoking(() => PdfSquare.In(new PdfRectangle(100, 100, 100 + 1e-6, 200))).Should().Throw<ArgumentException>().WithParameterName("area");
        FluentActions.Invoking(() => PdfLine.Between(new(5, 5), new(5, 5 + Hair))).Should().Throw<ArgumentException>().WithParameterName("end");
        FluentActions.Invoking(() => PdfPolyline.Through([new(5, 5), new(5, 5 + Hair)])).Should().Throw<ArgumentException>().WithParameterName("points");
    }

    /// <summary>A caption is drawn as the document is saved: what cannot be is refused as it is added, not at every save.</summary>
    [Fact]
    public void A_captioned_line_no_reader_holds_is_refused_when_added()
    {
        using var document = Open();
        var line = PdfLine.Between(new(0, 3e38), new(9, 3e38), line => line.WithLeaders(3e38).EndingIn(PdfLineEnding.ClosedArrow).Captioned("Width"));

        FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)0, line)).Should().Throw<ArgumentException>();
        document.Changes.Should().BeNull();
    }

    [Theory]
    [InlineData("ClosedArrow", 2)]
    [InlineData("Circle", 1)]
    [InlineData("Butt", 3)]
    public void A_caption_above_a_line_is_above_its_endings(string ending, double width)
    {
        PdfLine Line(PdfLineEnding start, PdfLineEnding end) =>
            PdfLine.Between(new(100, 50), new(120, 50), line => line.Outlined(width).StartingIn(start).EndingIn(end));
        var ended = Line(PdfLineEnding.None, PdfLineEnding.Create(ending));
        var top = Added(ended).Area!.Value.Top - 50;

        // The descenders of a text of 9 points go 3.15 below its baseline.
        var expected = FormattableString.Invariant($" {top + 3.15:0.####} Td");
        Captioned(ended with { Contents = "Width", IsCaptioned = true }).Drawn.Should().Contain(expected);
        Captioned(Line(PdfLineEnding.Create(ending), PdfLineEnding.None) with { Contents = "Width", IsCaptioned = true }).Drawn.Should().Contain(expected);
    }

    [Fact]
    public void A_polygon_closes_and_its_rectangle_holds_the_tips_of_its_corners()
    {
        PdfPoint[] points = [new(0, 0), new(0, 0), new(100, 0), new(100, 100), new(0, 0)];

        Drawn(PdfPolygon.Through(points)).Should().Be("1 0 0 RG|1 w|0 0 m|0 0 l|100 0 l|100 100 l|0 0 l|h|S");
        var area = Added(PdfPolygon.Through(points, polygon => polygon.Outlined(2))).Area!.Value;

        // An angle of 45 degrees: its tip is 1/sin(22.5) from the corner, half the line's width being 1.
        area.Left.Should().BeApproximately(-Math.Cos(Math.PI / 8) / Math.Sin(Math.PI / 8), 0.001);
        area.Top.Should().BeApproximately(100 + (Math.Cos(Math.PI / 8) / Math.Sin(Math.PI / 8)), 0.001);
        area.Right.Should().BeApproximately(101, 0.001);
        area.Bottom.Should().BeApproximately(-1, 0.001);
    }

    [Fact]
    public void A_corner_too_sharp_for_a_tip_has_none()
    {
        Added(PdfPolyline.Through([new(0, 0), new(100, 0), new(0, 1)])).Area.Should().Be(new PdfRectangle(-0.5, -0.5, 100.5, 1.5));
        Added(PdfPolyline.Through([new(0, 0), new(50, 0), new(100, 0), new(50, 0)])).Area.Should().Be(new PdfRectangle(-0.5, -0.5, 100.5, 0.5));
    }

    [Fact]
    public void A_polyline_ends_along_its_first_and_its_last_segments()
    {
        Drawn(PdfPolyline.Through([new(0, 0), new(0, 0), new(100, 0), new(100, 50), new(100, 50)], line => line.StartingIn(PdfLineEnding.Square).EndingIn(PdfLineEnding.ClosedArrow)))
            .Should().Contain("|3 0 m|100 0 l|100 42 l|S|").And.EndWith("|95.3812 42 m|100 50 l|104.6188 42 l|h|S");
        Drawn(PdfPolyline.Through([new(0, 0), new(100, 0)], line => line.EndingIn(PdfLineEnding.Diamond))).Should().Contain("|0 0 m|97 0 l|S|");
        Drawn(PdfPolyline.Through([new(0, 0), new(2, 0)], line => line.EndingIn(PdfLineEnding.Diamond))).Should().NotContain("0 0 m");
        Drawn(PdfPolyline.Through([new(0, 0), new(2, 0), new(2, 90)], line => line.StartingIn(PdfLineEnding.Diamond))).Should().Contain("|2 0 m|2 0 l|2 90 l|S|");
    }

    [Fact]
    public void Strokes_have_round_ends_and_a_point_alone_is_a_dot()
    {
        Drawn(PdfInk.Along([[new(20, 20), new(30, 40)], [new(60, 60)]], ink => ink.Outlined(3)))
            .Should().Be("1 0 0 RG|3 w|1 J|1 j|20 20 m|30 40 l|59.995 60 m|60.005 60 l|S", "pdf.js draws nothing of a line that has no length");
        Drawn(PdfInk.Along([[new(60, 60), new(60.00001, 60), new(60, 60)]])).Should().EndWith("|59.995 60 m|60.005 60 l|S");
        Drawn(PdfInk.Along([[new(60, 60), new(60, 60), new(60, 60.0001)]])).Should().EndWith("|60 60 m|60 60 l|60 60.0001 l|S");
        Added(PdfInk.Along([[new(60, 60)]], ink => ink.Outlined(3))).Area.Should().Be(new PdfRectangle(58.5, 58.5, 61.5, 61.5));
    }

    [Fact]
    public void A_shape_raises_the_document_to_the_version_it_needs()
    {
        PdfPoint[] points = [new(20, 20), new(80, 20), new(50, 70)];

        Version(PdfSquare.In(Area)).Should().Be("%PDF-1.5");
        Version(PdfCircle.In(Area)).Should().Be("%PDF-1.5");
        Version(PdfSquare.In(Area, square => square.Outlined(60))).Should().Be("%PDF-1.4", "it says no distance to its rectangle, and has a name");
        Version(PdfCircle.In(Area, circle => circle.Outlined(60).Filled(Yellow))).Should().Be("%PDF-1.4");
        Version(PdfInk.Along([points])).Should().Be("%PDF-1.4");
        Version(PdfInk.Along([points], ink => ink.Faded(0.5))).Should().Be("%PDF-1.4");
        Version(PdfPolygon.Through(points, polygon => polygon.Filled(Yellow))).Should().Be("%PDF-1.5");
        Version(PdfPolyline.Through(points, line => line.StartingIn(PdfLineEnding.Slash))).Should().Be("%PDF-1.6");
        Version(Line(_ => { })).Should().Be("%PDF-1.4");
        Version(Line(line => line.StartingIn(PdfLineEnding.OpenArrow))).Should().Be("%PDF-1.4");
        Version(Line(line => line.EndingIn(PdfLineEnding.Butt))).Should().Be("%PDF-1.5");
        Version(Line(line => line.WithLeaders(5))).Should().Be("%PDF-1.6");
        Version(Line(line => line.Captioned("60"))).Should().Be("%PDF-1.6");
        Version(Line(line => line.Captioned("A caption longer than the line it is about"))).Should().Be("%PDF-1.7");

        static PdfLine Line(Action<PdfLineBuilder> configure) => PdfLine.Between(new(20, 20), new(80, 20), configure);
    }

    [Fact]
    public void What_draws_nothing_or_nothing_the_standard_lists_is_refused()
    {
        var here = new PdfPoint(5, 5);

        FluentActions.Invoking(() => PdfSquare.In(new PdfRectangle(1, 1, 1, 5))).Should().Throw<ArgumentException>().WithParameterName("area");
        FluentActions.Invoking(() => PdfCircle.In(new PdfRectangle(1, 1, 1, 5))).Should().Throw<ArgumentException>().WithParameterName("area");
        FluentActions.Invoking(() => PdfLine.Between(here, here)).Should().Throw<ArgumentException>().WithParameterName("end");
        FluentActions.Invoking(() => PdfPolygon.Through([here, new(1, 1)])).Should().Throw<ArgumentException>().WithParameterName("points");
        FluentActions.Invoking(() => PdfPolygon.Through([here, here, here])).Should().Throw<ArgumentException>().WithParameterName("points");
        FluentActions.Invoking(() => PdfPolyline.Through([here])).Should().Throw<ArgumentException>().WithParameterName("points");
        FluentActions.Invoking(() => PdfPolyline.Through([])).Should().Throw<ArgumentException>().WithParameterName("points");
        FluentActions.Invoking(() => PdfPolyline.Through(null!)).Should().Throw<ArgumentNullException>().WithParameterName("points");
        FluentActions.Invoking(() => PdfSquare.In(new PdfRectangle(0, 0, 1e39, 5))).Should().Throw<ArgumentException>().WithParameterName("area").WithMessage("*1E+39*");
        FluentActions.Invoking(() => PdfCircle.In(new PdfRectangle(0, -1e39, 5, 5))).Should().Throw<ArgumentException>().WithParameterName("area");
        FluentActions.Invoking(() => PdfLine.Between(new(-1e39, 0), here)).Should().Throw<ArgumentException>().WithParameterName("start");
        FluentActions.Invoking(() => PdfLine.Between(here, new(0, 1e39))).Should().Throw<ArgumentException>().WithParameterName("end");
        FluentActions.Invoking(() => PdfPolyline.Through([here, new(1e39, 0)])).Should().Throw<ArgumentException>().WithParameterName("points");
        FluentActions.Invoking(() => PdfInk.Along([[new(0, 1e39)]])).Should().Throw<ArgumentException>().WithParameterName("strokes");
        FluentActions.Invoking(() => PdfInk.Along([])).Should().Throw<ArgumentException>().WithParameterName("strokes");
        FluentActions.Invoking(() => PdfInk.Along([[here], []])).Should().Throw<ArgumentException>().WithParameterName("strokes");
        FluentActions.Invoking(() => PdfInk.Along([null!])).Should().Throw<ArgumentException>().WithParameterName("strokes");
        FluentActions.Invoking(() => PdfInk.Along(null!)).Should().Throw<ArgumentNullException>().WithParameterName("strokes");
        var square = PdfSquare.In(Area);
        FluentActions.Invoking(() => square.ToBuilder().Outlined(0)).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => square with { LineStyle = null! }).Should().Throw<ArgumentNullException>().WithParameterName("LineStyle");
        FluentActions.Invoking(() => PdfLineStyle.Dashed(0, 2)).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => PdfLineStyle.Dashed(2, 0)).Should().Throw<ValueObjectException>();
        var line = PdfLine.Between(here, new(1, 1));
        FluentActions.Invoking(() => line with { EndEnding = PdfLineEnding.Create("Star") }).Should().Throw<ArgumentException>().WithParameterName("EndEnding").WithMessage("*Star*");
        FluentActions.Invoking(() => line.ToBuilder().Captioned(" \n")).Should().Throw<ArgumentException>().WithParameterName("text");
        FluentActions.Invoking(() => line.ToBuilder().Captioned("\ud800")).Should().Throw<ArgumentException>().WithParameterName("text");
        FluentActions.Invoking(() => line with { LeaderLength = double.NaN }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("LeaderLength");
    }

    /// <summary>What a shape draws over itself does not show through it, which the whole drawn at once has, and not each of its lines.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("Width")]
    public void A_faded_shape_is_drawn_whole_then_faded(string? caption)
    {
        using var document = Open();
        _ = Annotator.Add(document, (PdfPageIndex)0, PdfLine.Between(new(20, 50), new(180, 50), line => line.Faded(0.4)) with { Contents = caption, IsCaptioned = true });
        var (written, _) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            var entries = (PdfDictionary)written.GetObject(written.Annotations.Single().Id!.Value);
            var outer = entries.GetDictionary(PdfName.Get("AP"))!.GetStream(PdfName.Get("N"))!;
            var resources = outer.Dictionary.GetDictionary(PdfName.Resources)!;
            var inner = (PdfStream)resources.GetDictionary(PdfName.Get("XObject"))!.Single().Value.Resolve()!;

            Encoding.Latin1.GetString(outer.Decode().Span).Should().MatchRegex("^/\\w+ gs\n/\\w+ Do\n$");
            ((PdfDictionary)resources.GetDictionary(PdfName.Get("ExtGState"))!.Single().Value.Resolve()!).GetNumber(PdfName.Get("ca")).Should().Be(0.4);
            inner.Dictionary.GetDictionary(PdfName.Get("Group"))!.GetName(PdfName.Get("S"))!.Value.Should().Be("Transparency");
            Encoding.Latin1.GetString(inner.Decode().Span).Should().Contain(" l\n").And.NotContain(" gs");
            entries.GetNumber(PdfName.Get("CA")).Should().Be(0.4);
            inner.Dictionary.GetArray(PdfName.Get("BBox"))!.Select(side => side.AsNumber()).Should().Equal(outer.Dictionary.GetArray(PdfName.Get("BBox"))!.Select(side => side.AsNumber()));
        }
    }

    [Fact]
    public void The_rest_of_a_shape_is_said_by_a_callback()
    {
        var here = new PdfPoint(5, 5);

        FluentActions.Invoking(() => PdfSquare.In(Area, null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");
        FluentActions.Invoking(() => PdfCircle.In(Area, null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");
        FluentActions.Invoking(() => PdfLine.Between(here, new(1, 1), null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");
        FluentActions.Invoking(() => PdfPolygon.Through([here], null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");
        FluentActions.Invoking(() => PdfPolyline.Through([here], null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");
        FluentActions.Invoking(() => PdfInk.Along([[here]], null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");
    }

    [Fact]
    public void A_shape_does_not_follow_the_points_it_was_given()
    {
        PdfPoint[] points = [new(20, 20), new(80, 20), new(50, 70)];
        PdfPoint[][] strokes = [points];
        var (polygon, ink) = (PdfPolygon.Through(points), PdfInk.Along(strokes));

        polygon.Should().Be(PdfPolygon.Through([.. points]));
        ink.Should().Be(PdfInk.Along([[.. points]]));
        points[0] = new PdfPoint(0, 0);
        polygon.Points[0].Should().Be(new PdfPoint(20, 20));
        ink.Strokes[0][0].Should().Be(new PdfPoint(20, 20));
    }

    /// <summary>Whatever its points, its line and its endings, no point a shape draws comes nearer to the edge of its rectangle than half its line.</summary>
    [Fact]
    public void The_rectangle_of_a_shape_holds_all_it_draws()
    {
        var shapes =
            from numbers in Gen.Choose(-500, 500).ArrayOf(12)
            from tenths in Gen.Choose(1, 200)
            from start in Gen.Elements(PdfLineEnding.KnownValues.ToArray())
            from end in Gen.Elements(PdfLineEnding.KnownValues.ToArray())
            from leader in Gen.Choose(-40, 40)
            from kind in Gen.Choose(0, 5)
            let points = numbers.Chunk(2).Select(pair => new PdfPoint(pair[0], pair[1])).ToArray()
            where points.Distinct().Count() == points.Length && points[0].X != points[1].X && points[0].Y != points[1].Y
            select kind switch
            {
                0 => PdfLine.Between(points[0], points[1], line => line.Outlined(tenths / 10d).StartingIn(start).EndingIn(end).WithLeaders(leader)),
                1 => PdfPolyline.Through(points, line => line.Outlined(tenths / 10d).StartingIn(start).EndingIn(end)),
                2 => PdfPolygon.Through(points, polygon => polygon.Outlined(tenths / 10d)),
                3 => PdfInk.Along([points[..3], points[3..]], ink => ink.Outlined(tenths / 10d)),
                4 => PdfSquare.In(new PdfRectangle(points[0].X, points[0].Y, points[1].X, points[1].Y), square => square.Outlined(tenths / 10d)),
                _ => (PdfShape)PdfCircle.In(new PdfRectangle(points[0].X, points[0].Y, points[1].X, points[1].Y), circle => circle.Outlined(tenths / 10d)),
            };

        Check.One(Config.QuickThrowOnFailure.WithMaxTest(500), Prop.ForAll(shapes.ToArbitrary(), shape =>
        {
            using var document = Open();
            var annotation = Annotator.Add(document, (PdfPageIndex)0, shape);
            var area = annotation.Area!.Value;

            foreach (var line in Content((PdfDictionary)document.GetObject(annotation.Id!.Value)).Split('\n'))
            {
                var words = line.Split(' ');

                if (words[^1] is not ("m" or "l" or "c" or "re"))
                {
                    continue;
                }

                var at = words[..^1].Select(word => double.Parse(word, System.Globalization.CultureInfo.InvariantCulture)).ToArray();

                if (words[^1] == "re")
                {
                    (at[2], at[3]) = (at[0] + at[2], at[1] + at[3]);
                }

                foreach (var pair in at.Chunk(2))
                {
                    // A rectangle its line covers whole has no room for half of it on each side.
                    var (across, up) = ((Math.Min(shape.LineWidth, area.Width * 0.99) / 2) - 0.001, (Math.Min(shape.LineWidth, area.Height * 0.99) / 2) - 0.001);
                    pair[0].Should().BeInRange(area.Left + across, area.Right - across);
                    pair[1].Should().BeInRange(area.Bottom + up, area.Top - up);
                }
            }
        }));
    }

    private static PdfAnnotation Added(PdfShape shape)
    {
        using var document = Open();
        return Annotator.Add(document, (PdfPageIndex)0, shape);
    }

    private static PdfDictionary Entries(PdfShape shape)
    {
        using var document = Open();
        return (PdfDictionary)document.GetObject(Annotator.Add(document, (PdfPageIndex)0, shape).Id!.Value);
    }

    /// <summary>Gives the content of a shape's appearance, its operators apart by bars.</summary>
    private static string Drawn(PdfShape shape)
    {
        using var document = Open();
        var entries = (PdfDictionary)document.GetObject(Annotator.Add(document, (PdfPageIndex)0, shape).Id!.Value);
        return Content(entries).Trim().Replace('\n', '|');
    }

    /// <summary>Gives a line with a caption as a save writes it.</summary>
    private static (PdfDictionary Entries, string Drawn) Captioned(PdfLine line, string page = "")
    {
        using var document = Open(page);
        _ = Annotator.Add(document, (PdfPageIndex)0, line);
        var (written, _) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            var entries = (PdfDictionary)written.GetObject(written.Annotations.Single().Id!.Value);
            return (entries, Content(entries));
        }
    }

    private static string Content(PdfDictionary annotation) =>
        Encoding.Latin1.GetString(annotation.GetDictionary(PdfName.Get("AP"))!.GetStream(PdfName.Get("N"))!.Decode().Span);

    private static string Version(PdfShape shape)
    {
        using var document = (PdfDocument)new PdfReader().Open(new TestSupport.TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] >>")
            .BuildClassic(1, version: "1.2"));
        _ = Annotator.Add(document, (PdfPageIndex)0, shape);
        using var output = new MemoryStream();
        _ = document.Save(output);
        return Encoding.ASCII.GetString(output.ToArray(), 0, 8);
    }

    private static PdfDocument Open(string page = "") => (PdfDocument)new PdfReader().Open(ImposedDocument.Of([page]));
}
