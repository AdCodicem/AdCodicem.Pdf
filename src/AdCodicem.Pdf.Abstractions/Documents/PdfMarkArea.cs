namespace AdCodicem.Pdf.Documents;

/// <summary>What part of a page a mark's place is counted from.</summary>
public enum PdfMarkArea
{
    /// <summary>What a reader sees of the page: its crop box, within its media box. The default.</summary>
    VisibleArea,

    /// <summary>The page once trimmed: its trim box, or the visible area where it has none.</summary>
    TrimBox,

    /// <summary>The whole medium: its media box. What lies outside the visible area is not shown.</summary>
    MediaBox,
}
