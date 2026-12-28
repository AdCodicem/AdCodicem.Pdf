namespace AdCodicem.Pdf.Fonts;

/// <summary>Whether a face stands upright or leans.</summary>
public enum PdfFontSlope
{
    /// <summary>Upright: what CSS names <c>normal</c>.</summary>
    Upright,

    /// <summary>Leaning, with letters drawn for it.</summary>
    Italic,

    /// <summary>Leaning, with the upright letters slanted.</summary>
    Oblique,
}
