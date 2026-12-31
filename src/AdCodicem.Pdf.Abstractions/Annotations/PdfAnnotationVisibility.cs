namespace AdCodicem.Pdf.Annotations;

/// <summary>Where an annotation we write is seen.</summary>
public enum PdfAnnotationVisibility
{
    /// <summary>On the screen and on paper.</summary>
    EverywhereAlike,

    /// <summary>On paper alone.</summary>
    OnlyWhenPrinted,

    /// <summary>On the screen alone.</summary>
    OnlyOnScreen,
}
