using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>The transformations of a page's coordinates.</summary>
public class PageMatrixTests
{
    private static readonly PdfRectangle Visible = new(10, 20, 110, 220);

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(90, 0, 200)]
    [InlineData(180, 200, 400)]
    [InlineData(270, 400, 0)]
    public void A_page_is_shown_turned_clockwise_from_its_lower_left_corner(int degrees, double x, double y)
    {
        // The page's lower left corner goes up to the top left when the page turns by a quarter, then on clockwise.
        var display = PageMatrix.ToDisplay(Visible, PdfPageRotation.Create(degrees), 2);

        display.Apply(10, 20).Should().Be((x, y));
        var shown = display.Apply(Visible);
        (shown.Left, shown.Bottom).Should().Be((0d, 0d));
        shown.Width.Should().Be(degrees % 180 == 0 ? 200 : 400);
    }

    public static MatrixTheoryData<int, double> TurnsAndUnits => new([0, 90, 180, 270], [2, 1e200, 1e-200]);

    /// <summary>The units are those whose square a double does not hold, which <see cref="PageMatrix.Inverse"/> divides by.</summary>
    [Theory]
    [MemberData(nameof(TurnsAndUnits))]
    public void What_is_shown_goes_back_to_where_it_is_on_the_page(int degrees, double unit)
    {
        var rotation = PdfPageRotation.Create(degrees);
        var (x, y) = PageMatrix.ToDisplay(Visible, rotation, unit).Apply(3, 7);
        var (backX, backY) = PageMatrix.FromDisplay(Visible, rotation, unit).Apply(x, y);
        backX.Should().BeApproximately(3, 1e-9);
        backY.Should().BeApproximately(7, 1e-9);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void A_turn_turns_by_as_many_quarters_as_it_is_given(int quarters) => PageMatrix.Turn(quarters).Quarters.Should().Be(quarters);

    [Theory]
    [InlineData(double.MaxValue, 1)]
    [InlineData(double.MaxValue, 100)]
    [InlineData(1e38, 100)]
    public void A_box_goes_no_farther_than_a_reader_holds(double far, double scale)
    {
        foreach (var degrees in (int[])[0, 90, 180, 270])
        {
            var moved = PageMatrix.Turn(degrees / 90).Then(PageMatrix.Scaling(scale)).Apply(new PdfRectangle(-far, -far, far, far));

            moved.Should().Be(new PdfRectangle(-float.MaxValue, -float.MaxValue, float.MaxValue, float.MaxValue));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void An_inverse_undoes_its_matrix(int degrees)
    {
        var display = PageMatrix.ToDisplay(Visible, PdfPageRotation.Create(degrees), 2);

        display.Then(display.Inverse()).Apply(3, 7).Should().Be((3d, 7d));
        display.Scale.Should().Be(2);
        display.ExchangesAxes.Should().Be(degrees % 180 != 0);
        display.X(3, 7).Should().Be(display.Apply(3, 7).X);
        display.Y(3, 7).Should().Be(display.Apply(3, 7).Y);
    }
}
