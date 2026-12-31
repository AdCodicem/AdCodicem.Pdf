using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>Where <see cref="AnnotationPlacement"/> puts an annotation's appearance.</summary>
public sealed class AnnotationPlacementTests
{
    [Fact]
    public void Whatever_the_box_and_the_matrix_the_box_moved_covers_the_area()
    {
        var number = Gen.Choose(-2_000, 2_000).Select(static value => value / 8.0);
        var length = Gen.Choose(1, 4_000).Select(static value => value / 8.0);
        var box = Gen.Zip(Gen.Zip(number, number), Gen.Zip(length, length)).Select(static of => new PdfRectangle(of.Item1.Item1, of.Item1.Item2, of.Item1.Item1 + of.Item2.Item1, of.Item1.Item2 + of.Item2.Item2));

        // Turned by any angle, scaled, skewed and mirrored: any matrix that leaves a surface.
        var matrix = Gen.ArrayOf(number, 6).Select(static of => new PageMatrix(of[0] / 50, of[1] / 50, of[2] / 50, of[3] / 50, of[4], of[5]))
            .Where(static of => Math.Abs((of.A * of.D) - (of.B * of.C)) > 1e-3);

        Check.One(
            Config.QuickThrowOnFailure.WithMaxTest(2_000),
            Prop.ForAll(Gen.Zip(Gen.Zip(box, matrix), box).ToArbitrary(), of =>
            {
                var ((drawn, own), area) = of;
                var placement = AnnotationPlacement.Of(drawn, own, area, PdfPageRotation.None)!.Value;
                var corners = new[] { (drawn.Left, drawn.Bottom), (drawn.Right, drawn.Bottom), (drawn.Left, drawn.Top), (drawn.Right, drawn.Top) }
                    .Select(corner => own.Then(placement).Apply(corner.Item1, corner.Item2)).ToArray();

                corners.Min(static corner => corner.X).Should().BeApproximately(area.Left, 1e-6);
                corners.Max(static corner => corner.X).Should().BeApproximately(area.Right, 1e-6);
                corners.Min(static corner => corner.Y).Should().BeApproximately(area.Bottom, 1e-6);
                corners.Max(static corner => corner.Y).Should().BeApproximately(area.Top, 1e-6);
            }));
    }

    [Theory]
    [InlineData(0, 100, 180)]
    [InlineData(90, 120, 200)]
    [InlineData(180, 100, 220)]
    [InlineData(270, 80, 200)]
    public void What_stays_upright_hangs_from_the_upper_left_corner_of_its_area_whatever_the_rotation(int rotation, double x, double y)
    {
        var turn = PdfPageRotation.Create(rotation);
        var placement = AnnotationPlacement.Of(new PdfRectangle(0, 0, 10, 20), PageMatrix.Identity, new PdfRectangle(100, 180, 110, 200), turn)!.Value;
        var seen = placement.Then(PageMatrix.ToDisplay(new PdfRectangle(0, 0, 200, 300), turn, 1));

        placement.Apply(0, 20).Should().Be((100, 200), "that corner does not move");
        placement.Apply(0, 0).Should().Be((x, y));
        (seen.A, seen.B, seen.C, seen.D).Should().Be((1, 0, 0, 1), "a reader sees it upright");
    }

    [Theory]
    [InlineData(0, 10, 10, 10, 1)]
    [InlineData(10, 0, 10, 10, 1)]
    [InlineData(10, 10, 0, 10, 1)]
    [InlineData(10, 10, 10, 0, 1)]
    [InlineData(10, 10, 10, 10, 0)]
    [InlineData(10, 10, 10, 10, 1e308)]
    [InlineData(10, 10, 10, 10, double.NaN)]
    public void What_has_no_surface_or_no_size_a_number_holds_is_put_nowhere(double width, double height, double across, double up, double scale) =>
        AnnotationPlacement.Of(new PdfRectangle(0, 0, width, height), PageMatrix.Scaling(scale), new PdfRectangle(5, 5, 5 + across, 5 + up), PdfPageRotation.None).Should().BeNull();
}
