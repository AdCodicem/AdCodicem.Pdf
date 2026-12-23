using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Images;

/// <summary>How many of an image's stored columns, and rows, an inch holds.</summary>
/// <param name="X">The columns an inch holds.</param>
/// <param name="Y">The rows an inch holds.</param>
internal readonly record struct ImageResolution(double X, double Y)
{
    /// <summary>The millimeters of an inch.</summary>
    private const double Inch = 25.4;

    /// <summary>
    /// Gets a value indicating whether both are resolutions an image is taken at: a file that states another — zero, one, a
    /// number no scanner has — states none.
    /// </summary>
    public bool IsPlausible => Plausible(X) && Plausible(Y);

    /// <summary>Gives a resolution stated in dots per centimeter.</summary>
    public static ImageResolution PerCentimeter(double x, double y) => new(x * Inch / 10, y * Inch / 10);

    /// <summary>Gives a resolution stated in dots per meter.</summary>
    public static ImageResolution PerMeter(double x, double y) => new(x * Inch / 1000, y * Inch / 1000);

    private static bool Plausible(double value) => value is >= PdfImagePageOptions.LeastResolution and <= PdfImagePageOptions.GreatestResolution;
}
