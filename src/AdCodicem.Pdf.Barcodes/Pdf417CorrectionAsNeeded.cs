namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// The level the standard recommends for the length of the content (ISO/IEC 15438, Table E.1), 2 to 5, or the highest under it that leaves the content room.
/// </summary>
public sealed record Pdf417CorrectionAsNeeded : Pdf417Correction;
