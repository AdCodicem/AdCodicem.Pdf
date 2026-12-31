namespace AdCodicem.Pdf.Documents;

/// <summary>Where something of a page is seen: on a screen, on paper, or on both.</summary>
public enum PdfVisibility
{
    /// <summary>On the screen and on paper.</summary>
    EverywhereAlike,

    /// <summary>On paper alone.</summary>
    OnlyWhenPrinted,

    /// <summary>On the screen alone.</summary>
    OnlyOnScreen,
}
