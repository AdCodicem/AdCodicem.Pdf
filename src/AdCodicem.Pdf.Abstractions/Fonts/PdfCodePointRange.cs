namespace AdCodicem.Pdf.Fonts;

/// <summary>A run of Unicode code points, from <paramref name="First"/> to <paramref name="Last"/> inclusive.</summary>
/// <param name="First">The run's first code point.</param>
/// <param name="Last">The run's last code point, <paramref name="First"/> or later.</param>
public readonly record struct PdfCodePointRange(int First, int Last);
