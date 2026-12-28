namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What a face's tables say of it, as fontTools reads them; null for what the font does not hold.</summary>
public sealed record RefereeFaceNumbers(
    int UnitsPerEm,
    double[] Box,
    int GlyphCount,
    int[] Line,
    int? Weight,
    int? Type,
    int[]? Strikeout,
    int[]? Heights,
    int[]? Underline,
    double? Angle,
    string[] Families,
    string[] Styles,
    string[] PostScript);
