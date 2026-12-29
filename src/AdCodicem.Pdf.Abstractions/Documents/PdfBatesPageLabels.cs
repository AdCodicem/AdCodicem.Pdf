namespace AdCodicem.Pdf.Documents;

/// <summary>What <see cref="IPdfStamper.Number"/> does with the document's page labels, which a viewer shows and lets its reader go to.</summary>
public enum PdfBatesPageLabels
{
    /// <summary>The labels stay as they are, those an earlier numbering mirrored included. The default.</summary>
    Keep,

    /// <summary>
    /// The label of each page numbered is its Bates number, as it is stamped, in place of the one it had
    /// (<see cref="PdfOperationCode.PageLabelsReplaced"/>). A page not numbered keeps the label it shows.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The labels stay once the numbers are removed (<see cref="IPdfStamper.Remove"/>), or replaced by a numbering that does not mirror its own.
    /// </para>
    /// <para>
    /// A label can end with a number, not with a text after it: with a suffix, or past 2,147,483,647, each page has a label range of its
    /// own, where the pages of a document share a few otherwise. Each costs about 30 bytes in the file, before compression, and 400 in memory
    /// until the document is closed: 262 KB and 3.5 MB for a document of 9,302 pages, against 220 bytes and 2 KB without a suffix.
    /// </para>
    /// </remarks>
    Mirror,
}
