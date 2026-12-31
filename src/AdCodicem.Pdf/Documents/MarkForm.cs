namespace AdCodicem.Pdf.Documents;

/// <summary>How a mark is written, which where it is seen (<see cref="PdfMark.Visibility"/>) and what the document is settle (<see cref="MarkLayers.Judge"/>).</summary>
internal enum MarkForm
{
    /// <summary>In the page's content, as it is: seen everywhere.</summary>
    Content,

    /// <summary>In the page's content, in a layer whose usages say where it is seen.</summary>
    Layer,

    /// <summary>As the appearance of an annotation, whose flags say where it is seen: the page's content is left as it is.</summary>
    Annotation,
}
