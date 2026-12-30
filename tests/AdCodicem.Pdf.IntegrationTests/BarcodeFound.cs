namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>A code zxing-cpp found.</summary>
/// <param name="Symbology">What it names its symbology.</param>
/// <param name="Identifier">Its AIM symbology identifier, <c>]C0</c> for a Code 128.</param>
/// <param name="Bytes">Its content, in hexadecimal.</param>
public sealed record BarcodeFound(string Symbology, string Identifier, string Bytes);
