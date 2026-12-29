namespace AdCodicem.Pdf.Documents;

/// <summary>Which pages of a piece bear its whole exhibit stamp (<see cref="PdfExhibitStamp.Extent"/>).</summary>
public enum PdfExhibitExtent
{
    /// <summary>The piece's first page alone.</summary>
    FirstPage,

    /// <summary>Each of its pages.</summary>
    EveryPage,
}
