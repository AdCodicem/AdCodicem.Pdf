namespace AdCodicem.Pdf.Barcodes;

/// <summary>What the place of a code asks for: nothing under a code drawn on a page, a form or a stamp with <see cref="BarcodeCanvasExtensions"/>.</summary>
/// <remarks>A code drawn over content needs a <see cref="BarcodeColorBackground"/>, white most often.</remarks>
public sealed record BarcodeBackgroundAsNeeded : BarcodeBackground;
