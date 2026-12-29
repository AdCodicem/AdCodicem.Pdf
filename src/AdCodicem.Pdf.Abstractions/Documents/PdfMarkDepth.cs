namespace AdCodicem.Pdf.Documents;

/// <summary>Whether a mark is drawn over what a page shows, or under it.</summary>
public enum PdfMarkDepth
{
    /// <summary>
    /// Over it: nothing of the page hides the mark. The default. On a page whose content is damaged, where viewers would not show it, the
    /// mark is drawn under it, and the save's report says so (<see cref="PdfOperationCode.MarkPlacedUnder"/>).
    /// </summary>
    Over,

    /// <summary>Under it: a page that paints its whole background, as a scanned one does, hides the mark.</summary>
    Under,
}
