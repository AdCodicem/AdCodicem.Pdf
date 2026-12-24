namespace AdCodicem.Pdf.Documents;

/// <summary>The strategy that starts a part at each page a bookmark of one level leads to (<see cref="PdfSplitStrategy.ByOutline"/>).</summary>
/// <remarks>
/// <para>
/// A part holds the pages from the one its bookmark leads to up to the next a bookmark of the same level leads to, under any
/// parent, in the order of the pages; its title is the bookmark's, and its outline the bookmark with those below it. Bookmarks
/// that lead to one page open one part, which has them all and the title of the first
/// (<see cref="PdfOperationCode.SplitBoundariesJoined"/>). The pages before the first go where
/// <see cref="PdfSplitOptions.FrontMatter"/> says.
/// </para>
/// <para>
/// A bookmark of the level that leads to no page starts no part: it goes, with those below it, to the part that holds the
/// page the first of them to lead to one leads to. One with none, and the bookmarks above the level, are in no part's outline
/// (<see cref="PdfOperationCode.OutlineItemDropped"/>).
/// </para>
/// <para>
/// A part a page listed again starts (<see cref="PdfOperationCode.PageRepeated"/>) has the title of the one it continues, its
/// first 200 characters where it is longer, and the bookmarks that lead to its own pages or out of the document, those
/// above them included.
/// </para>
/// </remarks>
public sealed record PdfOutlineSplitStrategy : PdfSplitStrategy
{
    internal PdfOutlineSplitStrategy(int level) => Level = level;

    /// <summary>Gets the level of the bookmarks that start parts, counted from 1, the top one.</summary>
    public int Level { get; }
}
