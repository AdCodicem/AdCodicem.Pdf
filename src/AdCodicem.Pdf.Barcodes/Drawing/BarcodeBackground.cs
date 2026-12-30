using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// What lies under a code, over its whole size, quiet zone included: a <see cref="BarcodeBackgroundAsNeeded"/>, a <see cref="BarcodeNoBackground"/> or a
/// <see cref="BarcodeColorBackground"/>.
/// </summary>
public closed record BarcodeBackground
{
    /// <summary>Gets the color painted under a code drawn on a canvas; null for none.</summary>
    internal PdfColor? OnCanvas => this switch
    {
        BarcodeBackgroundAsNeeded or BarcodeNoBackground => null,
        BarcodeColorBackground background => background.Color,
    };

    /// <summary>Gets what lies under a code of a mark, on a page whose content it may cover: white where nothing was asked.</summary>
    internal BarcodeBackground OnReceivedPage => this switch
    {
        BarcodeBackgroundAsNeeded => new BarcodeColorBackground(PdfColor.White),
        BarcodeNoBackground or BarcodeColorBackground => this,
    };
}
