using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>The pages media queries are answered for: those the options ask for, whatever <c>@page</c> makes of them, which a query may be around.</summary>
/// <param name="Width">Their width, in CSS pixels.</param>
/// <param name="Height">Their height, in CSS pixels.</param>
/// <param name="Resolution">The points per inch of what prints them.</param>
internal sealed record CssMedia(double Width, double Height, double Resolution)
{
    /// <summary>The CSS pixels of a point: 96 to the inch against 72.</summary>
    internal const double PixelsPerPoint = 96.0 / 72;

    /// <summary>Gives the pages of a render.</summary>
    /// <param name="options">Its options.</param>
    /// <returns>The pages.</returns>
    public static CssMedia Of(PdfRenderOptions options) =>
        new(options.PageSize.Width * PixelsPerPoint, options.PageSize.Height * PixelsPerPoint, options.Resolution.Value);
}
