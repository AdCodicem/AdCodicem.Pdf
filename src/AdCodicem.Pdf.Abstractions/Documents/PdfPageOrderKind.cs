namespace AdCodicem.Pdf.Documents;

/// <summary>In which order a document made of parts lists their pages (<see cref="PdfPageOrder"/>).</summary>
public enum PdfPageOrderKind
{
    /// <summary>One part after the other (<see cref="PdfPageOrder.Sequential"/>).</summary>
    Sequential = 0,

    /// <summary>Groups of pages of each part in turn (<see cref="PdfPageOrder.Collate"/>).</summary>
    Collate,

    /// <summary>The fronts of the first part and the backs of the second, in turn (<see cref="PdfPageOrder.Duplex"/>).</summary>
    Duplex,
}
