using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>
/// Walks nodes in the order of the document, each element when it starts and when it ends, with how each is shown: what is not is walked all the same, for
/// what is looked for in all of it.
/// </summary>
/// <remarks>Its stack is its own, not the thread's: a document nests its elements as deep as whoever wrote it wishes.</remarks>
internal sealed class ContentWalk
{
    private readonly Stack<Level> _above = new();
    private Level _level;

    /// <summary>Starts a walk, before its first node.</summary>
    /// <param name="nodes">The nodes.</param>
    public ContentWalk(INodeList nodes) => _level = new Level(nodes, 0, null, ElementDisplay.Block, TextLook.Initial, IsShown: true);

    /// <summary>Gets the node the walk is at.</summary>
    public INode Current { get; private set; } = null!;

    /// <summary>Gets how many elements <see cref="Current"/> is in, of those walked.</summary>
    public int Depth { get; private set; }

    /// <summary>Gets a value indicating whether the walk is at the end of <see cref="Current"/>, an element, rather than at its start.</summary>
    public bool IsEnd { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="Current"/> is shown: neither it nor an element it is in is <see cref="ElementDisplay.None"/>.</summary>
    public bool IsShown { get; private set; }

    /// <summary>Gets how <see cref="Current"/>, an element, takes part in the layout.</summary>
    public ElementDisplay Display { get; private set; }

    /// <summary>Gets how <see cref="Current"/>, a text, looks.</summary>
    public TextLook Look { get; private set; }

    /// <summary>Goes to the next node, or to the end of an element all of whose nodes were walked.</summary>
    /// <returns>Whether there is one.</returns>
    public bool MoveNext()
    {
        if (_level.Next < _level.Nodes.Length)
        {
            var node = _level.Nodes[_level.Next];
            _level = _level with { Next = _level.Next + 1 };
            (Current, Depth, IsEnd, IsShown, Display, Look) = (node, _above.Count, false, _level.IsShown, ElementDisplay.Inline, _level.Look);

            if (node is IElement element)
            {
                Display = ElementDisplays.Of(element);
                IsShown = _level.IsShown && Display != ElementDisplay.None;
                _above.Push(_level);
                _level = new Level(element.ChildNodes, 0, element, Display, _level.Look.In(element.LocalName), IsShown);
            }

            return true;
        }

        if (_level.Element is not { } ended)
        {
            return false;
        }

        (Current, IsEnd, IsShown, Display) = (ended, true, _level.IsShown, _level.Display);
        _level = _above.Pop();
        Depth = _above.Count;
        return true;
    }

    /// <summary>An element under way: its nodes, and the one that comes next.</summary>
    private readonly record struct Level(INodeList Nodes, int Next, IElement? Element, ElementDisplay Display, TextLook Look, bool IsShown);
}
