using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>What the options of a page's geometry refuse.</summary>
public class PageGeometryValueTests
{
    public static TheoryData<double> NoMargin => [-1, double.NaN, double.PositiveInfinity];

    [Theory]
    [MemberData(nameof(NoMargin))]
    public void A_margin_is_no_less_than_0(double margin)
    {
        ((Action)(() => _ = PdfCropArea.Margins(margin))).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("left");
        ((Action)(() => _ = PdfCropArea.Margins(0, margin, 0, 0))).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("top");
        ((Action)(() => _ = PdfCropArea.Margins(0, 0, margin, 0))).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("right");
        ((Action)(() => _ = PdfCropArea.Margins(0, 0, 0, margin))).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("bottom");
        ((Action)(() => _ = new PdfPageFitOptions { Margin = margin })).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Margin");
    }

    [Fact]
    public void A_value_that_is_none_of_its_enumeration_is_refused()
    {
        ((Action)(() => _ = new PdfPageFitOptions { Scale = (PdfPageFitScale)9 })).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => _ = new PdfPageFitOptions { HorizontalAlignment = (PdfHorizontalAlignment)9 })).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => _ = new PdfPageFitOptions { VerticalAlignment = (PdfVerticalAlignment)9 })).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void A_rectangle_that_covers_no_area_is_refused()
    {
        ((Action)(() => _ = PdfCropArea.Rectangle(default))).Should().Throw<ArgumentException>().WithParameterName("box");
        ((Action)(() => _ = PdfBoxChange.Set(default))).Should().Throw<ArgumentException>().WithParameterName("box");
    }

    [Fact]
    public void A_box_has_a_change_and_the_media_box_is_never_removed()
    {
        ((Action)(() => _ = new PdfPageBoxChanges { Media = PdfBoxChange.Remove })).Should().Throw<ArgumentException>().WithParameterName("Media");
        ((Action)(() => _ = new PdfPageBoxChanges { Media = null! })).Should().Throw<ArgumentNullException>();
        ((Action)(() => _ = new PdfPageBoxChanges { Crop = null! })).Should().Throw<ArgumentNullException>();
        ((Action)(() => _ = new PdfPageBoxChanges { Bleed = null! })).Should().Throw<ArgumentNullException>();
        ((Action)(() => _ = new PdfPageBoxChanges { Trim = null! })).Should().Throw<ArgumentNullException>();
        ((Action)(() => _ = new PdfPageBoxChanges { Art = null! })).Should().Throw<ArgumentNullException>();
    }
}
