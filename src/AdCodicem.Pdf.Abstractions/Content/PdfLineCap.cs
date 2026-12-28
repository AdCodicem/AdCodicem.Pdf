namespace AdCodicem.Pdf.Content;

/// <summary>The shape at the ends of open lines stroked (ISO 32000-1, 8.4.3.3).</summary>
public enum PdfLineCap
{
    /// <summary>Squared off at the line's end.</summary>
    Butt = 0,

    /// <summary>A half circle around the line's end.</summary>
    Round = 1,

    /// <summary>Squared off half the line's width past its end.</summary>
    ProjectingSquare = 2,
}
