using System.Globalization;
using AdCodicem.Pdf.Documents;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>Where a stamp stands (M09, slice 2): the nine places, upright as the page's reader sees it, whatever the page.</summary>
public sealed class StampPlacementTests
{
    /// <summary>The size of the stamp placed, in points on paper.</summary>
    private const double Width = 60;
    private const double Height = 20;

    private static readonly PdfStamper Stamper = new();

    public static TheoryData<int, double> Pages
    {
        get
        {
            var data = new TheoryData<int, double>();

            foreach (var rotation in new[] { 0, 90, 180, 270 })
            {
                data.Add(rotation, 1);
                data.Add(rotation, 2.5);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void A_stamp_stands_upright_in_each_of_the_nine_places(int rotation, double unit)
    {
        // Its media starts away from the origin, its crop box within it, its trim box within that.
        double[] media = [-50, 30, 550, 830];
        double[] crop = [0, 100, 400, 700];
        double[] trim = [20, 150, 390, 640];
        var entries = string.Create(
            CultureInfo.InvariantCulture,
            $"/MediaBox [{string.Join(' ', media)}] /CropBox [{string.Join(' ', crop)}] /TrimBox [{string.Join(' ', trim)}] /Rotate {rotation} /UserUnit {unit}");

        foreach (var (area, box) in new[] { (PdfMarkArea.VisibleArea, crop), (PdfMarkArea.TrimBox, trim), (PdfMarkArea.MediaBox, media) })
        {
            foreach (var anchor in Enum.GetValues<PdfMarkAnchor>())
            {
                var place = new PdfMarkPlace { Anchor = anchor, Area = area, HorizontalOffset = 11, VerticalOffset = 7 };
                var shape = Placed(entries, Block with { Place = place });
                var (width, height) = rotation % 180 == 0 ? ((box[2] - box[0]) * unit, (box[3] - box[1]) * unit) : ((box[3] - box[1]) * unit, (box[2] - box[0]) * unit);
                var name = anchor.ToString();
                var left = name.EndsWith("Left", StringComparison.Ordinal) ? 11 : name.EndsWith("Right", StringComparison.Ordinal) ? width - 11 - Width : (width / 2) + 11 - (Width / 2);
                var bottom = name.StartsWith("Bottom", StringComparison.Ordinal) ? 7 : name.StartsWith("Top", StringComparison.Ordinal) ? height - 7 - Height : (height / 2) + 7 - (Height / 2);
                var because = $"{anchor} of {area}, turned by {rotation}, units of {unit}";

                ShouldBeAt(Seen(shape.Origin), left, bottom, because);
                ShouldBeAt(Seen(shape.Across), left + Width, bottom, because);
                ShouldBeAt(Seen(shape.Up), left, bottom + Height, because);
            }

            // Where a point of the page's own space is seen, in points from the lower-left corner of the box as shown (ISO 32000-1, 7.7.3.3).
            (double X, double Y) Seen((double X, double Y) point) => rotation switch
            {
                90 => ((point.Y - box[1]) * unit, (box[2] - point.X) * unit),
                180 => ((box[2] - point.X) * unit, (box[3] - point.Y) * unit),
                270 => ((box[3] - point.Y) * unit, (point.X - box[0]) * unit),
                _ => ((point.X - box[0]) * unit, (point.Y - box[1]) * unit),
            };
        }
    }

    [Fact]
    public void A_stamp_is_whole_on_the_page_and_touches_the_edges_it_was_put_at_whatever_the_page()
    {
        var numbers = Gen.ArrayOf(Gen.Choose(0, 1_000_000), 10).ToArbitrary();

        Check.One(PropertyTests.Settings, Prop.ForAll(numbers, n =>
        {
            // Two corners of a crop box in any order, within the media box; a turn; a unit; a place; an angle.
            double[] crop = [n[0] % 900, n[1] % 900, n[2] % 900, n[3] % 900];
            var (left, right) = (Math.Min(crop[0], crop[2]) - 300, Math.Max(crop[0], crop[2]) - 299);
            var (bottom, top) = (Math.Min(crop[1], crop[3]) - 300, Math.Max(crop[1], crop[3]) - 299);
            var unit = 0.1 + (n[4] % 50 / 10.0);
            var anchor = (PdfMarkAnchor)(n[5] % 9);
            var corners = n[6] % 2 == 0 ? $"{left} {bottom} {right} {top}" : $"{right} {top} {left} {bottom}";
            var entries = string.Create(CultureInfo.InvariantCulture, $"/MediaBox [-300 -300 601 601] /CropBox [{corners}] /Rotate {n[7] % 4 * 90} /UserUnit {unit}");
            var shape = Placed(entries, Block with { Place = new PdfMarkPlace { Anchor = anchor }, Angle = PdfMarkAngle.Create(n[8] % 360) });

            var turned = n[7] % 2 == 1;
            var name = anchor.ToString();
            var points = Corners(shape);
            var (lowX, highX, lowY, highY) = (points.Min(point => point.X), points.Max(point => point.X), points.Min(point => point.Y), points.Max(point => point.Y));
            const double Close = 0.01;

            // Whole on the page.
            var within = lowX >= left - Close && highX <= right + Close && lowY >= bottom - Close && highY <= top + Close;

            // As near an edge as the anchor asks: its name's two words are the edges as shown, a turn takes each to the next.
            string[] edges = ["Top", "Right", "Bottom", "Left"];
            double[] gaps = [top - highY, right - highX, lowY - bottom, lowX - left];
            var touches = edges.Index().Where(edge => name.Contains(edge.Item, StringComparison.Ordinal))
                .All(edge => Math.Abs(gaps[(edge.Index - (n[7] % 4) + 4) % 4]) <= Close);
            var centered = name.StartsWith("Center", StringComparison.Ordinal) || name.EndsWith("Center", StringComparison.Ordinal);
            var middle = !centered || Math.Abs(turned ? (highY + lowY) - (top + bottom) : (highX + lowX) - (right + left)) <= 2 * Close;

            return within && touches && middle;
        }));
    }

    /// <summary>Where the stamp's own lower-left corner is, then its upper-right one, in the box it takes once turned.</summary>
    [Theory]
    [InlineData(90, Height, 0, 0, Width)]
    [InlineData(-90, 0, Width, Height, 0)]
    [InlineData(180, Width, Height, 0, 0)]
    public void A_stamp_is_turned_counterclockwise_and_placed_by_the_box_it_then_takes(double degrees, double originX, double originY, double farX, double farY)
    {
        var shape = Placed("/MediaBox [0 0 400 400]", Block.ToBuilder().Turned(degrees).AtBottomLeft(0, 0).Build());

        ShouldBeAt(shape.Origin, originX, originY, "its origin");
        ShouldBeAt(Corners(shape)[3], farX, farY, "its far corner");
    }

    [Fact]
    public void A_stamp_turned_by_an_angle_keeps_its_size_and_its_box_at_its_place()
    {
        var shape = Placed("/MediaBox [0 0 400 400]", Block.ToBuilder().Turned(30).AtTopRight(10, 10).Build());
        var corners = Corners(shape);

        corners.Max(corner => corner.X).Should().BeApproximately(390, 0.01);
        corners.Max(corner => corner.Y).Should().BeApproximately(390, 0.01);
        Math.Atan2(shape.Across.Y - shape.Origin.Y, shape.Across.X - shape.Origin.X).Should().BeApproximately(Math.PI / 6, 1e-4);
        Length(shape.Origin, shape.Across).Should().BeApproximately(Width, 0.01);
        Length(shape.Origin, shape.Up).Should().BeApproximately(Height, 0.01);
    }

    [Theory]
    [InlineData(0, 30, 100, 0.5)]
    [InlineData(0, 100, 5, 0.25)]
    [InlineData(90, 100, 30, 0.5)]
    [InlineData(0, 60, 20, 1)]
    public void A_stamp_larger_than_its_area_is_scaled_down_to_fit_there(double degrees, double width, double height, double scale)
    {
        var shape = Placed(string.Create(CultureInfo.InvariantCulture, $"/MediaBox [0 0 {width} {height}]"), Block.ToBuilder().Turned(degrees).Build());

        Length(shape.Origin, shape.Across).Should().BeApproximately(Width * scale, 0.001);
        var corners = Corners(shape);
        ((corners.Min(corner => corner.X) + corners.Max(corner => corner.X)) / 2).Should().BeApproximately(width / 2, 0.001);
        ((corners.Min(corner => corner.Y) + corners.Max(corner => corner.Y)) / 2).Should().BeApproximately(height / 2, 0.001);
        corners.Should().OnlyContain(corner => corner.X > -0.001 && corner.Y > -0.001 && corner.X < width + 0.001 && corner.Y < height + 0.001);
    }

    [Theory]
    [InlineData("/MediaBox [0 0 595 842]", 45)]
    [InlineData("/MediaBox [0 0 842 595]", 45)]
    [InlineData("/MediaBox [0 0 595 842] /Rotate 90 /UserUnit 1.5", 45)]
    public void A_watermark_reaches_across_the_page(string entries, double degrees)
    {
        using var saved = Stamped(entries, PdfStamp.Watermark("CONFIDENTIAL"));
        var page = StampedPage.Of(saved);
        var line = ShownText.Of(page.Suffix, page.Resources).Should().ContainSingle().Subject;
        var seen = Content.ContentMatrix.OfPage(saved.Pages[(PdfPageIndex)0]);
        var (start, end) = (seen.Apply(line.X, line.Y), seen.Apply(line.End, line.EndY));
        var area = seen.Apply(saved.Pages[(PdfPageIndex)0].CropBox);

        line.Text.Should().Be("CONFIDENTIAL");
        (Math.Atan2(end.Y - start.Y, end.X - start.X) * 180 / Math.PI).Should().BeApproximately(degrees, 0.01);
        var across = Math.Min(area.Width, area.Height);
        (end.X - start.X).Should().BeInRange(across * 0.8, across);
        start.X.Should().BeGreaterThan(0);
        end.X.Should().BeLessThan(area.Width);
    }

    /// <summary>A stamp whole on the page keeps the distance asked from its edge; one its distance leaves no room is as large as the area lets it.</summary>
    [Theory]
    [InlineData(PdfMarkAnchor.BottomLeft, 24, 10, 24, 176)]
    [InlineData(PdfMarkAnchor.TopRight, 24, 10, 0, 176)]
    [InlineData(PdfMarkAnchor.MiddleLeft, 24, 0, 24, 176)]
    [InlineData(PdfMarkAnchor.TopCenter, 20, 0, 40, 160)]
    [InlineData(PdfMarkAnchor.Center, -20, 0, 0, 160)]
    [InlineData(PdfMarkAnchor.BottomLeft, -30, 0, -30, 200)]
    [InlineData(PdfMarkAnchor.BottomLeft, 200, 0, 200, 200)]
    [InlineData(PdfMarkAnchor.BottomLeft, 250, 0, 250, 200)]
    public void A_stamp_too_wide_for_the_room_its_place_leaves_is_scaled_down_to_it(PdfMarkAnchor anchor, double across, double up, double left, double width)
    {
        var stamp = Drawing(400, 40) with { Place = new PdfMarkPlace { Anchor = anchor, HorizontalOffset = across, VerticalOffset = up } };
        var shape = Placed("/MediaBox [0 0 200 200]", stamp);
        shape.Origin.X.Should().BeApproximately(left, 0.01);
        (shape.Across.X - shape.Origin.X).Should().BeApproximately(width, 0.01);
        (shape.Up.Y - shape.Origin.Y).Should().BeApproximately(width / 10, 0.01);
    }

    [Theory]
    [InlineData(PdfMarkAnchor.TopLeft, 30, 0, 170)]
    [InlineData(PdfMarkAnchor.BottomCenter, 30, 30, 170)]
    [InlineData(PdfMarkAnchor.MiddleRight, 30, 60, 140)]
    [InlineData(PdfMarkAnchor.Center, -30, 0, 140)]
    public void A_stamp_too_high_for_it_is_too(PdfMarkAnchor anchor, double up, double bottom, double height)
    {
        var shape = Placed("/MediaBox [0 0 200 200]", Drawing(40, 400) with { Place = new PdfMarkPlace { Anchor = anchor, VerticalOffset = up } });
        shape.Origin.Y.Should().BeApproximately(bottom, 0.01);
        (shape.Up.Y - shape.Origin.Y).Should().BeApproximately(height, 0.01);
    }

    /// <summary>Numbers no page has, which a file may hold all the same: nothing throws, and what is written reads back.</summary>
    [Theory]
    [InlineData("/MediaBox [0 0 200 200] /UserUnit UNIT")]
    [InlineData("/MediaBox [0 0 200 200] /UserUnit 0.TINY1")]
    [InlineData("/MediaBox [0 0 200 200] /UserUnit 0.TINY000000000000000000001")]
    [InlineData("/MediaBox [0 0 0.TINY1 200]")]
    [InlineData("/MediaBox [0 0 UNIT UNIT] /UserUnit UNIT")]
    [InlineData("/MediaBox [-UNIT -UNIT UNIT UNIT] /Rotate 90")]
    public void A_page_of_no_size_a_page_has_is_marked_all_the_same(string entries)
    {
        entries = entries.Replace("UNIT", $"1{new string('0', 300)}.0", StringComparison.Ordinal).Replace("TINY", new string('0', 300), StringComparison.Ordinal);

        foreach (var stamp in new[] { Block, PdfStamp.CreateBuilder().Line("Page {page}").Framed(_ => { }).AtTopRight().Turned(12).Build() })
        {
            using var saved = Stamped(entries, stamp);
            StampedPage.OperatorsOf(StampedPage.Of(saved).Suffix).Should().Contain("cm");
        }
    }

    /// <summary>The square of its unit is 0 in a double: the stamp is as wide as the page all the same.</summary>
    [Fact]
    public void A_page_of_a_unit_next_to_nothing_is_marked_in_its_middle()
    {
        using var saved = Stamped($"/MediaBox [0 0 200 300] /UserUnit 0.{new string('0', 170)}1", Block);
        StampedPage.Of(saved).Suffix.Should().Contain("3.3333333333 0 0 3.3333333333 100 150 cm");
    }

    [Fact]
    public void A_mark_is_placed_on_the_page_as_the_edits_after_it_leave_it()
    {
        using var document = new PdfReader().Open(File("/MediaBox [0 0 400 300]"));
        Stamper.Stamp(document, Block.ToBuilder().AtTopLeft(0, 0).Build());
        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);
        using var saved = Saved(document);

        // The top left of the page turned clockwise is the lower left of the one before.
        ShouldBeAt(Shape(saved).Up, 0, 0, "the corner of the stamp at the page's");
    }

    /// <summary>What takes the page's content elsewhere takes no mark along, put before or after.</summary>
    [Fact]
    public void A_mark_stands_in_the_corner_of_a_page_whose_content_moves()
    {
        using var document = new PdfReader().Open(File("/MediaBox [0 0 400 300] /Rotate 90"));
        Stamper.Stamp(document, Block.ToBuilder().AtBottomLeft(0, 0).Build());
        document.Pages.Only(0).Crop(PdfCropArea.Margins(50));
        document.Pages.Only(0).FlattenRotation();
        Stamper.Stamp(document, Block.ToBuilder().AtTopRight(0, 0).KnownAs("second").Build());
        using var saved = Saved(document);

        var page = StampedPage.Of(saved);
        var visible = saved.Pages[(PdfPageIndex)0].CropBox;
        visible.Width.Should().BeApproximately(200, 1e-3, "the page was turned, and 50 points were cropped on each side");
        var shapes = DrawnShape.Of(page.Suffix, page.Resources);
        ShouldBeAt(shapes[0].Origin, visible.Left, visible.Bottom, "the first stamp's corner");
        ShouldBeAt((shapes[1].Across.X, shapes[1].Up.Y), visible.Right, visible.Top, "the second's");
    }

    private static PdfStamp Block { get; } = Drawing(Width, Height);

    private static PdfStamp Drawing(double width, double height) =>
        PdfStamp.CreateBuilder().Drawing(width, height, canvas => canvas.Content.Rectangle(0, 0, width, height).Fill()).Build();

    private static DrawnShape Placed(string entries, PdfStamp stamp)
    {
        using var saved = Stamped(entries, stamp);
        return Shape(saved);
    }

    private static DrawnShape Shape(PdfDocument saved)
    {
        var page = StampedPage.Of(saved);
        return DrawnShape.Of(page.Suffix, page.Resources).Should().ContainSingle().Subject;
    }

    private static PdfDocument Stamped(string entries, PdfStamp stamp)
    {
        using var document = new PdfReader().Open(File(entries));
        Stamper.Stamp(document, stamp);
        return Saved(document);
    }

    private static PdfDocument Saved(PdfDocument document)
    {
        var output = new MemoryStream();
        _ = document.Save(output);
        return new PdfReader().Open(output.ToArray());
    }

    private static byte[] File(string entries) => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, $"<< /Type /Page /Parent 2 0 R {entries} >>")
        .BuildClassic(1);

    private static (double X, double Y)[] Corners(DrawnShape shape) =>
        [shape.Origin, shape.Across, shape.Up, (shape.Across.X + shape.Up.X - shape.Origin.X, shape.Across.Y + shape.Up.Y - shape.Origin.Y)];

    private static double Length((double X, double Y) from, (double X, double Y) to) => Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Y - from.Y, 2));

    private static void ShouldBeAt((double X, double Y) point, double x, double y, string because)
    {
        point.X.Should().BeApproximately(x, 0.01, because);
        point.Y.Should().BeApproximately(y, 0.01, because);
    }
}
