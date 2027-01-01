using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Measures what the boxes of the margins of a page hold, which their sizes come from: the lines of their <c>content</c>, once its counters are known. What it gives is finite and no less than zero.</summary>
internal interface IPageMarginContents
{
    /// <summary>Gives the widths of what a box holds that depend on nothing around it (CSS Sizing 3, section 2.1).</summary>
    /// <param name="box">The box.</param>
    /// <returns>Its width with every break taken, and with none but those that are forced, in CSS pixels.</returns>
    (double Least, double Most) WidthsOf(in PageMarginStyle box);

    /// <summary>Gives the height of what a box holds.</summary>
    /// <param name="box">The box.</param>
    /// <param name="width">The width its lines have, in CSS pixels.</param>
    /// <returns>The height, in CSS pixels.</returns>
    double HeightOf(in PageMarginStyle box, double width);
}
