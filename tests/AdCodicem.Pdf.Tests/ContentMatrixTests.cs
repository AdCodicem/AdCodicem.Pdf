using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>The matrices that take a page's coordinates to where it is drawn: applied in order, and written as PDF reads them.</summary>
public class ContentMatrixTests
{
    [Fact]
    public void One_matrix_after_another_takes_a_point_where_both_do()
    {
        var turned = new ContentMatrix(0, -1, 1, 0, 0, 200);
        var placed = new ContentMatrix(0.5, 0, 0, 0.25, 30, 40);
        var (x, y) = turned.Apply(12, 34);

        turned.Then(placed).Apply(12, 34).Should().Be(placed.Apply(x, y));
        turned.Then(ContentMatrix.Identity).Should().Be(turned);
        ContentMatrix.Identity.Then(placed).Should().Be(placed);
    }

    [Fact]
    public void A_rectangle_lands_on_the_upright_one_that_holds_it()
    {
        new ContentMatrix(0, -1, 1, 0, 0, 200).Apply(new PdfRectangle(10, 20, 30, 60)).Should().Be(new PdfRectangle(20, 170, 60, 190));
        new ContentMatrix(1, 1, -1, 1, 0, 0).Apply(new PdfRectangle(0, 0, 10, 10)).Should().Be(new PdfRectangle(-10, 0, 10, 20));
    }

    [Fact]
    public void What_multiplies_coordinates_is_written_with_ten_decimals_and_the_rest_with_four()
    {
        Text(new ContentMatrix(1 / 3d, 0, -0d, 2, 1 / 3d, -0.00001).ToArray()).Should().Be("0.3333333333 0 0 2 0.3333 0");
        Text(ContentMatrix.ToArray(new PdfRectangle(0, 1 / 3d, 612, 1e12))).Should().Be("0 0.3333 612 1000000000000.0");
    }

    [Fact]
    public void Coordinates_past_what_a_number_holds_are_brought_back_to_what_it_does()
    {
        var huge = new ContentMatrix(double.MaxValue, 0, 0, double.MaxValue, 0, 0).Apply(new PdfRectangle(-1e300, -1, 1e300, 1));

        huge.Should().Be(new PdfRectangle(-float.MaxValue, -float.MaxValue, float.MaxValue, float.MaxValue));
        ContentMatrix.Number(double.NaN, 4).Should().Be(PdfInteger.Create(0));
        ContentMatrix.Number(double.NegativeInfinity, 4).AsNumber().Should().Be(-float.MaxValue);
    }

    private static string Text(PdfArray numbers) => string.Join(' ', numbers.Select(number => number.ToString()));
}
