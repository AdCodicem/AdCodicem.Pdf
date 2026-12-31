using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>The code's text printed under its bars, in their color.</summary>
/// <remarks>
/// Its size is ten modules, a quarter of the code's height and a billion points at most, and less where the text would be wider than the bars. The bars give it their
/// foot, so that the code keeps its height. Under an EAN or a UPC, the text is in groups with the longer bars going down between them, and the
/// first and the last digit of a UPC are 0.72 of that size. That leaves room for digits up to 0.88 of the size high, more than a text font's: those of a display
/// face may be higher, and touch the bars.
/// </remarks>
public sealed record BarcodeShownText : BarcodeText
{
    /// <summary>Initializes the text of a code.</summary>
    /// <param name="font">What it is drawn with.</param>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is null.</exception>
    public BarcodeShownText(PdfTextFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        Font = font;
    }

    /// <summary>Gets what it is drawn with.</summary>
    public PdfTextFont Font { get; }
}
