using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>How a <see cref="LinearBarcode"/> is drawn. Immutable, and safe to share; built by <see cref="CreateBuilder"/>.</summary>
public sealed record LinearBarcodeStyle
{
    /// <summary>The text of a code whose style names no font.</summary>
    internal static readonly BarcodeText SansSerif = new BarcodeShownText(PdfTextFont.OfFamily(PdfFontFamily.SansSerif));

    /// <summary>Gets the style of a code given none: black, nothing narrowed, its text under it.</summary>
    public static LinearBarcodeStyle Default { get; } = new();

    /// <summary>Gets the color of the bars; <see cref="PdfColor.Black"/> by default.</summary>
    /// <remarks>A laser scanner sees by red light: what is red is white to it, and what is blue or green, black.</remarks>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfColor Color
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Color));
            field = value;
        }
    } = PdfColor.Black;

    /// <summary>Gets what lies under the code; a <see cref="BarcodeBackgroundAsNeeded"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public BarcodeBackground Background
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Background));
            field = value;
        }
    } = new BarcodeBackgroundAsNeeded();

    /// <summary>
    /// Gets the part of a module each bar is narrowed by, half on each side, to make up for the ink a printer spreads; from 0, the default,
    /// to 0.5.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 0 to 0.5.</exception>
    public double Narrowing
    {
        get;
        init => field = Measures.Narrowing(value, nameof(Narrowing));
    }

    /// <summary>Gets what is printed under the bars; the code's text in the generic family <see cref="PdfFontFamily.SansSerif"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public BarcodeText Text
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Text));
            field = value;
        }
    } = SansSerif;

    /// <summary>Starts a style from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static LinearBarcodeStyleBuilder CreateBuilder() => new(Default);

    /// <summary>Starts a style from this one, which stays as it is.</summary>
    /// <returns>A builder that holds what this style holds.</returns>
    public LinearBarcodeStyleBuilder ToBuilder() => new(this);
}
