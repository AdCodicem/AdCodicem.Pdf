namespace AdCodicem.Pdf.Documents;

/// <summary>What a split does with a link whose page is in another part.</summary>
public enum PdfCrossPartLinks
{
    /// <summary>
    /// The link opens the other part's file, by the name the plan gives it (<see cref="PdfSplitPart.FileName"/>), at a named
    /// destination of that part. The default. The parts are to stay in one folder, under their names. Where several parts hold
    /// the page, it opens the first of them; one of the link's own part opens there. What a button or a bookmark runs first is
    /// led so too; an action that runs after another, or when a page is opened, goes nowhere.
    /// </summary>
    Remote,

    /// <summary>The link is removed.</summary>
    Drop,
}
