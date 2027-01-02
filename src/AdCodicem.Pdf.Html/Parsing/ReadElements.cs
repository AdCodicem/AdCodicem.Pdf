using System.Runtime.CompilerServices;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Parsing;

/// <summary>Lets go of the elements of a document that are on the pages written: each holds the one it is in, and so all that is in that one, for as long as a box of one of them is kept.</summary>
/// <remarks>What is taken out goes on for whoever holds it: its attributes, and the document it was read from, are as they were.</remarks>
internal sealed class ReadElements
{
    /// <summary>How many nodes the one they are in has at most for those read to be taken out: each has all those after it moved, a tenth of a second for so many. Of more, as the rows of a table of a thousand pages are, what is in each is taken out of it.</summary>
    internal const int MostBeside = 1 << 14;

    /// <summary>How many of the elements around are looked at: those farther have nothing to take out but where many start there at once, and a document may nest as many as it likes.</summary>
    internal const int MostAround = 256;

    /// <summary>For each node that has many in it, how far these were gone through.</summary>
    private readonly ConditionalWeakTable<INode, Emptied> _emptied = [];

    /// <summary>Takes out of the document what is before an element.</summary>
    /// <param name="element">The element, which stays where it is, with all it is in.</param>
    internal void LetGoBefore(IElement element)
    {
        INode inside = element;

        for (var level = 0; level < MostAround && inside.Parent is { } around; level++)
        {
            while (around.FirstChild is { } first && first != inside && around.ChildNodes.Length <= MostBeside)
            {
                around.RemoveChild(first);
            }

            if (around.ChildNodes.Length > MostBeside)
            {
                EmptyBefore(inside, around);
            }

            inside = around;
        }
    }

    private void EmptyBefore(INode node, INode around)
    {
        var emptied = _emptied.GetOrCreateValue(around);

        if (emptied.Last == node)
        {
            return;
        }

        emptied.Last = node;
        var end = emptied.Count;

        // From those done on: there may be as many as the document has, and a page for each.
        while (end < around.ChildNodes.Length && around.ChildNodes[end] != node)
        {
            end++;
        }

        // The footer of a table is laid out after the rows it may be written before.
        if (end == around.ChildNodes.Length)
        {
            return;
        }

        for (; emptied.Count < end; emptied.Count++)
        {
            var child = around.ChildNodes[emptied.Count];

            while (child.LastChild is { } last)
            {
                child.RemoveChild(last);
            }
        }
    }

    /// <summary>How far the nodes in one were gone through.</summary>
    private sealed class Emptied
    {
        /// <summary>Gets or sets how many have nothing in them any more.</summary>
        internal int Count { get; set; }

        /// <summary>Gets or sets that before which they were last let go of.</summary>
        internal INode? Last { get; set; }
    }
}
