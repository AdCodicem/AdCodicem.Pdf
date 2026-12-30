namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// What the place of a code asks for: nothing under a code drawn on a page, a form or a stamp with <see cref="BarcodeCanvasExtensions"/>, white under one a
/// mark's builder adds (<see cref="BarcodeStampExtensions"/>), which lies on what a page shows.
/// </summary>
/// <remarks>A code drawn on a canvas over content needs a <see cref="BarcodeColorBackground"/>, white most often.</remarks>
public sealed record BarcodeBackgroundAsNeeded : BarcodeBackground;
