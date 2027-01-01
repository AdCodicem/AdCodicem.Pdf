using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Parsing;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>
/// Walks the nodes of a part of a document in order, each element when it starts and when it ends, with the style of each that is shown: what is not is walked all
/// the same, for what is looked for in all of it.
/// </summary>
/// <remarks>Its stack is its own, not the thread's: a document nests its elements as deep as whoever wrote it wishes.</remarks>
internal sealed class ContentWalk
{
    private readonly Stack<Level> _above = new();
    private readonly DocumentStyles _styles;
    private Level _level;

    /// <summary>The index of the next element, which both the tree and the walk count in the order of the document.</summary>
    private int _next;

    /// <summary>Starts a walk, before its first node.</summary>
    /// <param name="part">The part.</param>
    /// <param name="tree">Its elements, those it is in included.</param>
    /// <param name="styles">Their styles.</param>
    public ContentWalk(DocumentPart part, ElementTree tree, DocumentStyles styles)
    {
        _styles = styles;
        _level = new Level(part.Nodes, 0, null, ElementDisplay.Block, null, IsShown: true);

        if (part.Body is { } body)
        {
            // A section inherits from the html and the body it is in, and is hidden with them.
            var root = Inside(tree[0].Source, 0, _level);

            for (_next = 1; !ReferenceEquals(tree[_next].Source, body); _next++)
            {
            }

            _level = Inside(body, _next++, root) with { Element = null };
        }
    }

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

    /// <summary>Gets the style of <see cref="Current"/> where it is shown, or for a text that of the element it is in.</summary>
    public ComputedStyle? Style { get; private set; }

    /// <summary>Goes to the next node, or to the end of an element all of whose nodes were walked.</summary>
    /// <returns>Whether there is one.</returns>
    public bool MoveNext()
    {
        if (_level.Next < _level.Nodes.Length)
        {
            var node = _level.Nodes[_level.Next];
            _level = _level with { Next = _level.Next + 1 };
            (Current, Depth, IsEnd, IsShown, Display, Style) = (node, _above.Count, false, _level.IsShown, ElementDisplay.Inline, _level.Style);

            if (node is IElement element)
            {
                _above.Push(_level);
                _level = Inside(element, _next++, _level);
                (IsShown, Display, Style) = (_level.IsShown, _level.Display, _level.Style);
            }

            return true;
        }

        if (_level.Element is not { } ended)
        {
            return false;
        }

        (Current, IsEnd, IsShown, Display, Style) = (ended, true, _level.IsShown, _level.Display, _level.Style);
        _level = _above.Pop();
        Depth = _above.Count;
        return true;
    }

    private Level Inside(IElement element, int index, in Level around)
    {
        // What nothing shows needs no style, nor does what is in it.
        var style = around.IsShown ? _styles.Of(index, around.Style).Style : null;
        var display = style is null ? ElementDisplay.None : DisplayOf(element, style);

        return new Level(element.ChildNodes, 0, element, display, style, display != ElementDisplay.None);
    }

    private static ElementDisplay DisplayOf(IElement element, ComputedStyle style) => element.LocalName switch
    {
        // What they hold is a drawing, a formula, or said in place of what is not played.
        "audio" or "iframe" or "math" or "svg" or "video" => ElementDisplay.None,
        _ => style.Box.Display switch
        {
            Keyword.None => ElementDisplay.None,
            Keyword.Inline or Keyword.InlineBlock or Keyword.InlineFlex or Keyword.InlineGrid or Keyword.InlineTable or Keyword.Contents or Keyword.Ruby => ElementDisplay.Inline,
            _ => ElementDisplay.Block,
        },
    };

    /// <summary>An element under way: its nodes, and the one that comes next.</summary>
    private readonly record struct Level(INodeList Nodes, int Next, IElement? Element, ElementDisplay Display, ComputedStyle? Style, bool IsShown);
}
