using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>The pages of a document laid on sheets, as the merges of its catalog see them: a page's place is its sheet's, which other pages share.</summary>
/// <param name="tree">The sheets' tree.</param>
/// <param name="pages">Where the pages lie.</param>
internal sealed class SheetPages(BalancedPageTree tree, ImposedPages pages) : IOutputPages
{
    /// <inheritdoc/>
    public int Count => tree.Count;

    /// <inheritdoc/>
    public PdfObjectId Page(int written) => tree.PageAt(Position(written));

    /// <inheritdoc/>
    public int Position(int written) => pages.SheetOf[written];

    /// <inheritdoc/>
    public PdfObjectId PageAt(int position) => tree.PageAt(position);
}
