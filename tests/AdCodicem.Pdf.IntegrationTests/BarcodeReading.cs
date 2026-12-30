namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What the decoders read on one rendering of a page.</summary>
/// <param name="Rasterizer">What rendered it: <c>poppler</c> or <c>mupdf</c>.</param>
/// <param name="Resolution">Its resolution, in dots per inch.</param>
/// <param name="Page">The page, from 1.</param>
/// <param name="Zxing">The codes zxing-cpp found.</param>
/// <param name="Zbar">The bytes of the codes zbar found, in hexadecimal; null for none, and where it was not asked.</param>
/// <param name="Dmtx">The bytes of the Data Matrix dmtxread found, in hexadecimal; null for none, where zxing-cpp found none, and where it was not asked.</param>
public sealed record BarcodeReading(string Rasterizer, int Resolution, int Page, IReadOnlyList<BarcodeFound> Zxing, string? Zbar = null, string? Dmtx = null);
