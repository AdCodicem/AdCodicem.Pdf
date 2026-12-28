namespace AdCodicem.Pdf.Content;

/// <summary>The shape at the corners of paths stroked (ISO 32000-1, 8.4.3.4).</summary>
public enum PdfLineJoin
{
    /// <summary>The outer edges run on until they meet, up to the miter limit, past which the corner is a bevel.</summary>
    Miter = 0,

    /// <summary>A circle around the corner.</summary>
    Round = 1,

    /// <summary>The notch between the two segments filled with a triangle.</summary>
    Bevel = 2,
}
