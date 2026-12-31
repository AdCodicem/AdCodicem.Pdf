using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>A mark as one save draws it on each of its pages.</summary>
internal interface IMarkLayout
{
    /// <summary>Draws the mark where it goes on <paramref name="page"/>, in the page's coordinates.</summary>
    /// <param name="page">The page, as the save leaves it.</param>
    /// <param name="fields">What fills the fields.</param>
    /// <param name="role">Whether it is drawn on the page itself, as an artifact, or in an annotation's appearance.</param>
    /// <param name="judge">What judges what its drawings draw by what the document claims.</param>
    /// <param name="content">What writes the content, which this finishes.</param>
    /// <returns>What the caller's drawing in it was scaled by to fit the page; 1 where it holds none there.</returns>
    double Draw(PdfPage page, IMarkFields fields, MarkRole role, ClaimJudge judge, PdfContentWriter content);
}
