using System.Collections;
using AdCodicem.Pdf.Html.Layout;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>What a block holds: blocks or lines, never both (CSS 2.2, section 9.2.1); the rows of a table; or what is in some of them.</summary>
internal union BlockContent(BlockChildren, InlineContent, TableGrid, TableBand);

/// <summary>The blocks in a block.</summary>
/// <remarks>
/// They are read one after the other and never counted, asked for by their place nor kept, so that each can be made when the layout comes to it and let go once
/// it is painted. They may be read again, from the first: a box that fits its content is measured, then laid out.
/// </remarks>
/// <param name="boxes">The blocks.</param>
internal sealed class BlockChildren(IEnumerable<Box> boxes) : IEnumerable<Box>
{
    private bool _isFirstKnown;

    /// <summary>How many were let go.</summary>
    private int _gone;

    /// <summary>
    /// Gets the first that is in the flow; null where there is none. It alone is kept: each page may ask for it, however many come before. That of a body given in
    /// sections is not, for it would keep the whole of its section: only the first page asks for it, which has it near.
    /// </summary>
    internal Box? FirstInFlow
    {
        get
        {
            if (boxes is SectionBlocks)
            {
                return boxes.FirstOrDefault(BoxOpening.Applies);
            }

            if (!_isFirstKnown)
            {
                (field, _isFirstKnown) = (boxes.FirstOrDefault(BoxOpening.Applies), true);
            }

            return field;
        }
    }

    /// <summary>Gives whether they are those of a body given in sections.</summary>
    /// <param name="sections">What the sections come to.</param>
    /// <returns>Whether they are.</returns>
    internal bool AreOf(SectionBlocks sections) => ReferenceEquals(boxes, sections);

    /// <summary>Lets go of the blocks before one, which no one reads again.</summary>
    /// <param name="index">How many they are.</param>
    /// <param name="isMeasured">Whether what they are in is as wide as they are: it may be measured again, for which those of a document given whole are kept.</param>
    internal void LetGoBefore(int index, bool isMeasured)
    {
        switch (boxes)
        {
            case SectionBlocks sections:
                sections.LetGoBefore(index);
                break;

            case Box?[] made when !isMeasured:
                // It may be asked for only once the block goes on.
                _ = FirstInFlow;

                // The rows just before are still asked for: for the borders they share with those that come.
                if (index > _gone && made[index - 1] is BlockBox { Content: TableBand last })
                {
                    last.Grid.LetGoBefore(last.Start);
                }

                made.AsSpan(_gone..index).Clear();
                _gone = index;
                break;
        }
    }

    /// <summary>Gets whether there is none.</summary>
    internal bool IsEmpty => !boxes.Any();

    /// <inheritdoc/>
    public IEnumerator<Box> GetEnumerator() => boxes.GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
