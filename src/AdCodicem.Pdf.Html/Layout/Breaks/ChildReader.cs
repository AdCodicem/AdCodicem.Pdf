using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Html.Boxes;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Reads the blocks in a block once, on as many pages as they take: it keeps those of the page under way, which may end before any of them, and no other.</summary>
/// <param name="children">The blocks.</param>
internal sealed class ChildReader(BlockChildren children)
{
    private readonly IEnumerator<Box> _children = children.GetEnumerator();
    private readonly List<Box> _read = [];

    /// <summary>How many blocks were let go.</summary>
    private int _gone;

    /// <summary>Gets a block.</summary>
    /// <param name="index">How many are before it: none that was let go.</param>
    /// <param name="child">The block.</param>
    /// <returns>Whether there is one.</returns>
    internal bool TryRead(int index, [NotNullWhen(true)] out Box? child)
    {
        while (_read.Count <= index - _gone)
        {
            if (!_children.MoveNext())
            {
                child = null;

                return false;
            }

            _read.Add(_children.Current);
        }

        child = _read[index - _gone];

        return true;
    }

    /// <summary>Lets go of the blocks before one.</summary>
    /// <param name="index">How many they are: they were all read.</param>
    /// <param name="isMeasured">Whether what they are in may be measured again, by them.</param>
    internal void LetGoBefore(int index, bool isMeasured)
    {
        _read.RemoveRange(0, index - _gone);
        _gone = index;
        children.LetGoBefore(index, isMeasured);
    }
}
