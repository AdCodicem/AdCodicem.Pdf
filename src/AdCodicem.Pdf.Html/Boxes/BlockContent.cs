using System.Collections;
using AdCodicem.Pdf.Html.Layout;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>What a block holds: blocks or lines, never both (CSS 2.2, section 9.2.1).</summary>
internal union BlockContent(BlockChildren, InlineContent);

/// <summary>The blocks in a block.</summary>
/// <remarks>
/// They are read one after the other and never counted, asked for by their place nor kept, so that each can be made when the layout comes to it and let go once
/// it is painted. They may be read again, from the first: a box that fits its content is measured, then laid out.
/// </remarks>
/// <param name="boxes">The blocks.</param>
internal sealed class BlockChildren(IEnumerable<Box> boxes) : IEnumerable<Box>
{
    private bool _isFirstKnown;

    /// <summary>Gets the first that is in the flow; null where there is none. It alone is kept: each page may ask for it, however many come before.</summary>
    internal Box? FirstInFlow
    {
        get
        {
            if (!_isFirstKnown)
            {
                (field, _isFirstKnown) = (boxes.FirstOrDefault(BoxOpening.Applies), true);
            }

            return field;
        }
    }

    /// <inheritdoc/>
    public IEnumerator<Box> GetEnumerator() => boxes.GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
