namespace AdCodicem.Pdf.Barcodes;

/// <summary>The level given, whatever the content: one higher than recommended, for a code that may be damaged.</summary>
/// <param name="Level">The level.</param>
public sealed record Pdf417CorrectionAtLevel(Pdf417CorrectionLevel Level) : Pdf417Correction;
