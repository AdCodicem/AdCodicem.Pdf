namespace AdCodicem.Pdf.Content;

/// <summary>How text is painted (ISO 32000-1, 9.3.6): its outlines filled, stroked, both or neither, and added to the clipping path or not.</summary>
public enum PdfTextRenderingMode
{
    /// <summary>Filled, as text usually is.</summary>
    Fill = 0,

    /// <summary>Stroked: its outlines alone.</summary>
    Stroke = 1,

    /// <summary>Filled, then stroked.</summary>
    FillAndStroke = 2,

    /// <summary>Neither: drawn invisible, and still extractable, as the text of a scan is.</summary>
    Invisible = 3,

    /// <summary>Filled, and added to the clipping path as the text object ends.</summary>
    FillAndClip = 4,

    /// <summary>Stroked, and added to the clipping path as the text object ends.</summary>
    StrokeAndClip = 5,

    /// <summary>Filled, stroked, and added to the clipping path as the text object ends.</summary>
    FillStrokeAndClip = 6,

    /// <summary>Added to the clipping path as the text object ends, and not painted.</summary>
    Clip = 7,
}
