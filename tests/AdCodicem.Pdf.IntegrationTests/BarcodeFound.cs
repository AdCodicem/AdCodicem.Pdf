namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>A code zxing-cpp found.</summary>
/// <param name="Symbology">What it names its symbology.</param>
/// <param name="Identifier">Its AIM symbology identifier, <c>]C0</c> for a Code 128.</param>
/// <param name="Bytes">Its content, in hexadecimal.</param>
/// <param name="Level">The level of correction of a QR Code, <c>M</c>, or the part of the codewords of a PDF417 that correct, <c>28%</c>; empty where the symbology has none.</param>
/// <param name="Version">The version of a QR Code; empty where the symbology has none.</param>
/// <param name="Mask">The mask of a QR Code; empty where the symbology has none.</param>
/// <param name="Upright">Whether it stands upright on the page as shown.</param>
public sealed record BarcodeFound(string Symbology, string Identifier, string Bytes, string Level, string Version, string Mask, bool Upright = true);
