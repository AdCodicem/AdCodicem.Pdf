using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>A mark as one save draws it on each of its pages.</summary>
internal interface IMarkLayout
{
    /// <summary>Draws the mark on <paramref name="page"/>, as an artifact: what assistive technology passes over, and no part of what the document says.</summary>
    /// <param name="page">The page, as the save leaves it.</param>
    /// <param name="fields">What fills the fields.</param>
    /// <param name="judge">What judges what its drawings draw by what the document claims.</param>
    /// <param name="content">What writes the content put around the page's.</param>
    /// <returns>What the caller's drawing in it was scaled by to fit the page; 1 where it holds none there.</returns>
    double Draw(PdfPage page, MarkFields fields, ClaimJudge judge, PdfContentWriter content);
}
