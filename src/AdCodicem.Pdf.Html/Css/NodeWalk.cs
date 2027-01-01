using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>Goes through an element and all that is in it, in document order, without recursion: a document may be as deep as it is long.</summary>
/// <param name="root">The element.</param>
internal sealed class NodeWalk(IElement root)
{
    private readonly Stack<(INodeList Nodes, int Next, int Parent)> _open = new();
    private int _count;

    /// <summary>Reads the next node.</summary>
    /// <param name="node">The node.</param>
    /// <param name="parent">The place of its parent among the elements read, or -1 for the root.</param>
    /// <returns>Whether there was one more.</returns>
    internal bool TryRead(out INode node, out int parent)
    {
        (node, parent) = (root, -1);

        if (_count == 0)
        {
            _open.Push((root.ChildNodes, 0, _count++));
            return true;
        }

        while (_open.TryPop(out var open))
        {
            if (open.Next == open.Nodes.Length)
            {
                continue;
            }

            (node, parent) = (open.Nodes[open.Next], open.Parent);
            _open.Push((open.Nodes, open.Next + 1, open.Parent));

            if (node is IElement)
            {
                _open.Push((node.ChildNodes, 0, _count++));
            }

            return true;
        }

        return false;
    }
}
