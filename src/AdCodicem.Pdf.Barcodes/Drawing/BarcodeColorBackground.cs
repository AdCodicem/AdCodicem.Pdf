using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>A color painted under a code, which hides what the page has there.</summary>
public sealed record BarcodeColorBackground : BarcodeBackground
{
    /// <summary>Initializes a background.</summary>
    /// <param name="color">The color, much lighter than the code's for a scanner to tell them apart.</param>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    public BarcodeColorBackground(PdfColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        Color = color;
    }

    /// <summary>Gets the color.</summary>
    public PdfColor Color { get; }
}
