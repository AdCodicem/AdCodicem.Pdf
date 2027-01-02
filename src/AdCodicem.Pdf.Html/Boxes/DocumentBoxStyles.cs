using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>Gives the boxes of a document the styles of its cascade. One for a walk through the document, whose order is that of <see cref="IBoxStyles"/>.</summary>
/// <param name="tree">The elements.</param>
/// <param name="styles">Their styles.</param>
internal sealed class DocumentBoxStyles(ElementTree tree, DocumentStyles styles) : IBoxStyles
{
    /// <summary>The element under way and those it is in that were asked for, each with its parts: as many as elements are nested.</summary>
    private readonly Stack<(int Element, IReadOnlyList<PartStyle> Parts)> _around = [];

    /// <summary>The index of the element last asked for: the next is after it, past what is in one that is not displayed.</summary>
    private int _index;

    /// <inheritdoc/>
    public string LanguageOf(IElement element) => tree.Names[tree[IndexOf(element)].Language];

    /// <inheritdoc/>
    public ComputedStyle StyleOf(IElement element, ComputedStyle? parent)
    {
        var index = IndexOf(element);

        while (_around.TryPeek(out var last) && tree[last.Element].End <= index)
        {
            _around.Pop();
        }

        var (style, parts) = styles.Of(index, parent);
        _around.Push((index, parts));

        return style;
    }

    /// <inheritdoc/>
    public ComputedStyle? StyleOf(IElement element, CssPseudoElement part, ComputedStyle own)
    {
        // What is above it is in it, and has ended.
        while (!ReferenceEquals(tree[_around.Peek().Element].Source, element))
        {
            _around.Pop();
        }

        foreach (var found in _around.Peek().Parts)
        {
            if (found.Part == part)
            {
                return found.Style;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public ComputedStyle AnonymousIn(ComputedStyle parent) => styles.AnonymousIn(parent);

    private int IndexOf(IElement element)
    {
        while (!ReferenceEquals(tree[_index].Source, element))
        {
            _index++;
        }

        return _index;
    }
}
