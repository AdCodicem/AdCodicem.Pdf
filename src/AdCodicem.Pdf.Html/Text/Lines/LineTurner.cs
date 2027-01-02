using System.Runtime.InteropServices;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>Puts what is on a line in the order it is drawn in, where a part of it is read from right to left (UAX #9, L2): used for one line after the other.</summary>
/// <remarks>
/// A box whose content is not side by side once in order is drawn in as many parts as that takes. The leftmost has what is around it on the left, the rightmost what is on its right (CSS 2.2, section
/// 8.6), where this line has them.
/// </remarks>
/// <param name="context">The text, and what is in it.</param>
internal sealed class LineTurner(LineContext context) : IDisposable
{
    private readonly BidiLine _order = new();
    private readonly List<byte> _levels = [];

    /// <summary>What parts one thing from the next in order, and takes no room: its level, and how many things are before it.</summary>
    private readonly List<(int Before, byte Level)> _bounds = [];

    /// <summary>What is not a box with something in it, and null for what parts two, in the order it is read; then in that it is drawn in.</summary>
    private readonly List<LineNode?> _leaves = [];
    private readonly List<LineNode> _ordered = [];

    private readonly List<Part> _parts = [];
    private readonly List<int> _entered = [];

    /// <summary>What is drawn, each after the box it is in, and that box.</summary>
    private readonly List<LineNode> _drawn = [];
    private readonly List<int> _parents = [];

    /// <summary>Parts what is on the line so far from what comes next, where an isolate starts or ends between them (UAX #9, BD8).</summary>
    /// <param name="before">How many things are on the line.</param>
    /// <param name="level">The level of what parts them; null where nothing does.</param>
    public void Separate(int before, byte? level)
    {
        if (level is { } known)
        {
            _bounds.Add((before, known));
        }
    }

    /// <summary>Puts what is on a line in order, and starts again with the next.</summary>
    /// <param name="nodes">What is on it, each after the box it is in, the line first; then the same as it is drawn. What is under each box is from left to right.</param>
    /// <param name="indent">Where its left is.</param>
    /// <param name="isRightToLeft">Whether its paragraph goes from right to left.</param>
    /// <param name="room">How far what is shown goes from the start, the indent in, where the rest gives its place to what is written at the end; null where all is shown.</param>
    /// <param name="marks">How many of the last nodes are what is written at the end, which stays.</param>
    public void Turn(List<LineNode> nodes, double indent, bool isRightToLeft, double? room, int marks)
    {
        Gather(nodes, isRightToLeft);
        Draw(nodes, indent);

        if (room is { } most && Shorten(nodes, indent, most, isRightToLeft, marks))
        {
            Draw(nodes, indent);
        }

        nodes.Clear();

        for (var index = 0; index < _drawn.Count; index++)
        {
            _drawn[index].Parent = _parents[index];
            nodes.Add(_drawn[index]);
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _order.Dispose();

    /// <summary>Finds what has a place of its own on the line, and the order it is drawn in.</summary>
    private void Gather(List<LineNode> nodes, bool isRightToLeft)
    {
        _leaves.Clear();
        _levels.Clear();
        _ordered.Clear();

        var bound = 0;

        for (var index = 1; index < nodes.Count; index++)
        {
            for (; bound < _bounds.Count && _bounds[bound].Before == index; bound++)
            {
                _leaves.Add(null);
                _levels.Add(_bounds[bound].Level);
            }

            // What is in a box comes right after it.
            if (nodes[index] is not BoxNode || index + 1 == nodes.Count || nodes[index + 1].Parent != index)
            {
                _leaves.Add(nodes[index]);
                _levels.Add(nodes[index].Level);
            }
        }

        _bounds.Clear();

        // A box with nothing in it goes with what comes after it, as browsers have it.
        var next = isRightToLeft ? (byte)1 : (byte)0;

        for (var index = _leaves.Count - 1; index >= 0; index--)
        {
            next = _levels[index] = _leaves[index] is BoxNode ? next : _levels[index];
        }

        foreach (var place in _order.Order(CollectionsMarshal.AsSpan(_levels)))
        {
            if (_leaves[place] is { } leaf)
            {
                _ordered.Add(leaf);
            }
        }
    }

    /// <summary>Puts the leaves side by side, and the boxes around them.</summary>
    private void Draw(List<LineNode> nodes, double indent)
    {
        _drawn.Clear();
        _parents.Clear();
        _parts.Clear();
        Add(nodes[0], 0);
        CollectionsMarshal.SetCount(_parts, nodes.Count);
        CollectionsMarshal.AsSpan(_parts).Clear();
        _parts[0] = new Part(0, 0, IsOpen: true);
        var current = 0;

        foreach (var leaf in _ordered)
        {
            var parent = leaf.Parent;

            for (; !_parts[parent].IsOpen; parent = nodes[parent].Parent)
            {
                _entered.Add(parent);
            }

            for (; current != parent; current = nodes[current].Parent)
            {
                _parts[current] = _parts[current] with { IsOpen = false };
            }

            for (var index = _entered.Count - 1; index >= 0; index--)
            {
                var box = (BoxNode)nodes[_entered[index]];
                var (part, known) = (_drawn.Count, _parts[_entered[index]]);
                Add(box.PartWith(known.First == 0 ? box.Edges.WithoutRight() : box.Edges.WithoutLeft().WithoutRight()), _parts[box.Parent].Last);
                _parts[_entered[index]] = new Part(known.First == 0 ? part : known.First, part, IsOpen: true);
            }

            _entered.Clear();
            current = leaf.Parent;
            Add(leaf, _parts[current].Last);
        }

        for (var index = 1; index < _parts.Count; index++)
        {
            if (_parts[index].First > 0)
            {
                var last = (BoxNode)_drawn[_parts[index].Last];
                last.Edges = last.Edges.WithRightOf(((BoxNode)nodes[index]).Edges);
            }
        }

        Place(indent);
    }

    private void Add(LineNode node, int parent)
    {
        _drawn.Add(node);
        _parents.Add(parent);
    }

    /// <summary>Gives each its place across the line.</summary>
    private void Place(double across)
    {
        var current = 0;

        for (var index = 1; index < _drawn.Count; index++)
        {
            Leave(_parents[index]);

            if (_drawn[index] is BoxNode box)
            {
                across += box.Open?.Left ?? box.Edges.Left;
                box.Left = across - box.Edges.Left + box.Edges.MarginLeft.Pixels;
                current = index;
            }
            else
            {
                var width = _drawn[index].Right - _drawn[index].Left;
                (_drawn[index].Left, _drawn[index].Right) = (across, across + width);
                across += width;
            }
        }

        Leave(0);
        _drawn[0].Right = across;

        void Leave(int parent)
        {
            for (; current != parent; current = _parents[current])
            {
                var box = (BoxNode)_drawn[current];
                box.Right = across + box.Edges.Right - box.Edges.MarginRight.Pixels;
                across += box.Open?.Right ?? box.Edges.Right;
            }
        }
    }

    /// <summary>Takes what there is no room for away from the end of the line, but for its first character (CSS Overflow 4, section 4); gives whether there was any.</summary>
    private bool Shorten(List<LineNode> nodes, double indent, double room, bool isRightToLeft, int marks)
    {
        // What is around the boxes that go over the whole of the line stays, where their style has it on each line.
        if (nodes.Count > 1 && nodes[1] is BoxNode { Open: { } open })
        {
            room -= isRightToLeft ? open.Left : open.Right;
        }

        // In the order the line goes from its start: what is written at the end is then the last.
        if (isRightToLeft)
        {
            _ordered.Reverse();
        }

        var (count, kept, isFirst) = (_ordered.Count - marks, 0, true);
        var (drawn, isOpen) = (isRightToLeft ? _drawn.Count - 1 : 0, false);

        // A box with nothing in it, or out of the flow, is not what is first, whatever the room.
        while (kept < count && !isOpen && (LineFinder.Fits(EndOf(_ordered[kept]), room) || (isFirst && _ordered[kept] is BoxNode or AsideNode)))
        {
            isFirst &= _ordered[kept] is BoxNode or AsideNode;

            while (_drawn[drawn] != _ordered[kept])
            {
                drawn += isRightToLeft ? -1 : 1;
            }

            if (!isFirst && !LineFinder.Fits(EndOf(_ordered[kept]) + AroundEndAfter(drawn, isRightToLeft), room))
            {
                // What it is in goes on past the end, as where there is no room for what is next in it.
                Open((BoxNode)nodes[_ordered[kept].Parent]);
                isOpen = true;
            }

            kept++;
        }

        var isOver = kept < count || isOpen;

        if (isOver)
        {
            for (var index = kept; index < count; index++)
            {
                Open((BoxNode)nodes[_ordered[index].Parent]);
            }

            var isShown = !isOpen && _ordered[kept] is TextNode { IsOfText: true } partly ? CutTo(partly, room - StartOf(partly), isRightToLeft, isFirst) : !isOpen && isFirst;
            kept += isShown ? 1 : 0;
            _ordered.RemoveRange(kept, count - kept);
        }

        if (isRightToLeft)
        {
            _ordered.Reverse();
        }

        return isOver;

        // A box that goes on past the end has nothing around it there.
        void Open(BoxNode box)
        {
            for (; box is { IsCut: false, Open: null }; box = (BoxNode)nodes[box.Parent])
            {
                (box.IsCut, box.Edges) = (true, isRightToLeft ? box.Edges.WithoutLeft() : box.Edges.WithoutRight());
            }
        }

        double EndOf(LineNode node) => isRightToLeft ? indent + nodes[0].Right - node.Left : node.Right;

        double StartOf(LineNode node) => isRightToLeft ? indent + nodes[0].Right - node.Right : node.Left;
    }

    /// <summary>Gives what is around the boxes that end right after something that is drawn, the way the line goes, but for those that go over the whole of it.</summary>
    private double AroundEndAfter(int drawn, bool isRightToLeft)
    {
        var (edges, box) = (0d, _parents[drawn]);
        var next = drawn + 1 < _drawn.Count ? _parents[drawn + 1] : 0;

        // On the left, a box ends where the first thing in it is.
        for (var first = drawn - 1; (isRightToLeft ? box == first : box != next) && _drawn[box] is BoxNode { Open: null } node; first--)
        {
            edges += isRightToLeft ? node.Edges.Left : node.Edges.Right;
            box = _parents[box];
        }

        return edges;
    }

    /// <summary>Leaves of a text what there is room for from the start of the line, be that its first letters or its last; gives whether something is left.</summary>
    private bool CutTo(TextNode node, double room, bool isRightToLeft, bool isFirst)
    {
        var (run, text) = (node.Run, context.Text);
        var isAlong = run.Settings.IsRightToLeft == isRightToLeft;
        var (from, to) = isAlong ? (run.Start, run.End) : (run.End, run.Start);
        var place = from;

        while (place != to)
        {
            var next = isAlong ? Math.Min(text.NextCharacter(place), to) : Math.Max(text.LastCharacter(place), to);

            if (!LineFinder.Fits(Math.Abs(text.AcrossTo(next) - text.AcrossTo(from)), room) && !(isFirst && place == from))
            {
                break;
            }

            place = next;
        }

        if (place == from)
        {
            return false;
        }

        node.Run = context.Cut(run, Math.Min(from, place), Math.Max(from, place));
        node.Right = node.Left + node.Run.Width;

        return true;
    }

    /// <summary>What a box is drawn in.</summary>
    /// <param name="First">Its leftmost part, by its place among what is drawn; 0 where it has none yet.</param>
    /// <param name="Last">Its rightmost.</param>
    /// <param name="IsOpen">Whether what comes next on the right may still be in that.</param>
    private readonly record struct Part(int First, int Last, bool IsOpen);
}
