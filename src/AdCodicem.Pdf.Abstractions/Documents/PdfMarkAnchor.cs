namespace AdCodicem.Pdf.Documents;

/// <summary>Where on a page a mark stands, as its reader sees the page: one of nine places.</summary>
public enum PdfMarkAnchor
{
    /// <summary>In the middle of the page.</summary>
    Center,

    /// <summary>In the top left corner.</summary>
    TopLeft,

    /// <summary>In the middle of the top edge.</summary>
    TopCenter,

    /// <summary>In the top right corner.</summary>
    TopRight,

    /// <summary>In the middle of the left edge.</summary>
    MiddleLeft,

    /// <summary>In the middle of the right edge.</summary>
    MiddleRight,

    /// <summary>In the bottom left corner.</summary>
    BottomLeft,

    /// <summary>In the middle of the bottom edge.</summary>
    BottomCenter,

    /// <summary>In the bottom right corner.</summary>
    BottomRight,
}
