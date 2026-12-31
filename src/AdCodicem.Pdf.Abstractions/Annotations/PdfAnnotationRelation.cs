namespace AdCodicem.Pdf.Annotations;

/// <summary>How an annotation is tied to the one it names as its parent, its <c>/RT</c> (ISO 32000-2, 12.5.6.2, table 173).</summary>
public enum PdfAnnotationRelation
{
    /// <summary>It answers it.</summary>
    Reply,

    /// <summary>It is one with it: what the parent says stands for both.</summary>
    Group,
}
