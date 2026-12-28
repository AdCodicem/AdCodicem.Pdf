namespace AdCodicem.Pdf.Content;

/// <summary>What is kept first of a color an output device cannot reproduce (ISO 32000-1, 8.6.5.8).</summary>
public enum PdfRenderingIntent
{
    /// <summary>The color itself, measured against no medium: the one a proof wants.</summary>
    AbsoluteColorimetric,

    /// <summary>The color, relative to the output medium's white: the default.</summary>
    RelativeColorimetric,

    /// <summary>The saturation, as a chart wants it.</summary>
    Saturation,

    /// <summary>The relations between colors, as a photograph wants them.</summary>
    Perceptual,
}
