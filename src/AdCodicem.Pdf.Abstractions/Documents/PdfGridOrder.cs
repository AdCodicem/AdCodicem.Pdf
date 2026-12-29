namespace AdCodicem.Pdf.Documents;

/// <summary>In which order the pages fill the cells of a grid (<see cref="PdfGridLayout"/>).</summary>
public enum PdfGridOrder
{
    /// <summary>Row by row, from the top. The default.</summary>
    Across,

    /// <summary>Column by column, each from its top.</summary>
    Down,
}
