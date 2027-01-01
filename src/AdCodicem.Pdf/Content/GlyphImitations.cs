namespace AdCodicem.Pdf.Content;

/// <summary>What of a style a face has no glyphs for, and its others imitate.</summary>
[Flags]
internal enum GlyphImitations
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>A bold: the letters are thickened.</summary>
    Bold = 1,

    /// <summary>An italic or an oblique: the letters are slanted.</summary>
    Oblique = 2,

    /// <summary>Small capitals: the run is of capitals, at a smaller size.</summary>
    SmallCapitals = 4,

    /// <summary>A superior or an inferior character: the run is at a smaller size, and away from the baseline.</summary>
    Position = 8,
}
