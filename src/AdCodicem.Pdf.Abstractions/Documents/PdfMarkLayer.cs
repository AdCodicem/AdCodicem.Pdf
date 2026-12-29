namespace AdCodicem.Pdf.Documents;

/// <summary>Whether a mark is drawn over what a page shows, or under it.</summary>
public enum PdfMarkLayer
{
    /// <summary>Over it: nothing of the page hides the mark. The default.</summary>
    Over,

    /// <summary>Under it: a page that paints its whole background, as a scanned one does, hides the mark.</summary>
    Under,
}
