using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>What a change of a page's geometry does to the coordinates of what lies on it.</summary>
/// <param name="Index">The page's index.</param>
/// <param name="Matrix">Where a point of the page goes.</param>
/// <param name="Inherited">The resources the page takes from a node above it; null where it has its own, or none.</param>
internal sealed record PageMove(int Index, PageMatrix Matrix, PageMove.NodeResources? Inherited = null) : PagePosition
{
    /// <summary>The resources a node of the page tree gives the pages below it.</summary>
    /// <param name="Node">The node's place in the list of pages.</param>
    /// <param name="Value">What the node holds.</param>
    internal readonly record struct NodeResources(int Node, PdfObject Value);
}
