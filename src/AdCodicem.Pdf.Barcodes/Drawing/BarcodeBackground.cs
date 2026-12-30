using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// What lies under a code, over its whole size, quiet zone included: a <see cref="BarcodeBackgroundAsNeeded"/>, a <see cref="BarcodeNoBackground"/> or a
/// <see cref="BarcodeColorBackground"/>.
/// </summary>
public closed record BarcodeBackground
{
    /// <summary>Gets the color painted under a code drawn on a canvas; null for none.</summary>
    // The marks of received pages, whose Barcode verb joins with them, put white in the place of BarcodeBackgroundAsNeeded: they land on the page's content.
    internal PdfColor? OnCanvas => this switch
    {
        BarcodeBackgroundAsNeeded or BarcodeNoBackground => null,
        BarcodeColorBackground background => background.Color,
    };
}
