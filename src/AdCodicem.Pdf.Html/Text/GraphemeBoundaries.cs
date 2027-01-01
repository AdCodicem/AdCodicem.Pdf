namespace AdCodicem.Pdf.Html.Text;

/// <summary>Finds where what a reader sees as one character ends, an extended grapheme cluster, from one code point to the next (UAX #29, 3.1.1).</summary>
/// <remarks>It reads nothing ahead nor back, so that a cluster of any length costs its code points.</remarks>
internal struct GraphemeBoundaries
{
    private GraphemeClass _last;
    private bool _isStarted;

    /// <summary>Whether an odd number of regional indicators comes before, one pair making a flag.</summary>
    private bool _isHalfFlag;

    /// <summary>Where a sequence of pictographs is: none, after one and what extends it, or after the joiner that follows.</summary>
    private PictographState _pictograph;

    /// <summary>Where a conjunct is: none, after a consonant, or after the virama that links it to the next.</summary>
    private ConjunctBreak _conjunct;

    private enum PictographState : byte
    {
        None,
        Pictograph,
        Joiner,
    }

    /// <summary>Reads the next code point of a text.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns>Whether a cluster starts with it.</returns>
    public bool StartsWith(int codePoint)
    {
        var value = GraphemeData.Values[(GraphemeData.Blocks[codePoint >> 8] << 8) | (codePoint & 0xFF)];
        var current = (GraphemeClass)(value & GraphemeData.ClassMask);

        // Most characters are of no class, and so is the one before them.
        if (value == 0 && _last == GraphemeClass.Other && _isStarted)
        {
            (_pictograph, _conjunct) = (PictographState.None, ConjunctBreak.None);
            return true;
        }

        var conjunct = (ConjunctBreak)((value >> GraphemeData.ConjunctShift) & GraphemeData.ConjunctMask);
        var isPictograph = (value & GraphemeData.Pictograph) != 0;
        var isStart = !_isStarted || !Extends(current, conjunct, isPictograph);

        _isHalfFlag = current == GraphemeClass.RegionalIndicator && !_isHalfFlag;
        _pictograph = isPictograph ? PictographState.Pictograph
            : _pictograph == PictographState.Pictograph && current == GraphemeClass.Extend ? PictographState.Pictograph
            : _pictograph == PictographState.Pictograph && current == GraphemeClass.ZWJ ? PictographState.Joiner
            : PictographState.None;
        _conjunct = conjunct switch
        {
            ConjunctBreak.Consonant => ConjunctBreak.Consonant,
            ConjunctBreak.Linker when _conjunct != ConjunctBreak.None => ConjunctBreak.Linker,
            ConjunctBreak.Extend => _conjunct,
            _ => ConjunctBreak.None,
        };
        _last = current;
        _isStarted = true;
        return isStart;
    }

    /// <summary>Gives whether a code point is of the cluster of the one before it.</summary>
    private readonly bool Extends(GraphemeClass current, ConjunctBreak conjunct, bool isPictograph)
    {
        if (_last is GraphemeClass.Control or GraphemeClass.CR or GraphemeClass.LF)
        {
            return _last == GraphemeClass.CR && current == GraphemeClass.LF; // GB3, GB4
        }

        return current switch
        {
            GraphemeClass.Control or GraphemeClass.CR or GraphemeClass.LF => false, // GB5
            GraphemeClass.Extend or GraphemeClass.ZWJ or GraphemeClass.SpacingMark => true, // GB9, GB9a
            _ when _last == GraphemeClass.Prepend => true, // GB9b
            GraphemeClass.L or GraphemeClass.LV or GraphemeClass.LVT when _last == GraphemeClass.L => true, // GB6
            GraphemeClass.V => _last is GraphemeClass.L or GraphemeClass.V or GraphemeClass.LV, // GB6, GB7
            GraphemeClass.T => _last is GraphemeClass.V or GraphemeClass.LV or GraphemeClass.T or GraphemeClass.LVT, // GB7, GB8
            GraphemeClass.RegionalIndicator => _isHalfFlag, // GB12, GB13
            _ => (conjunct == ConjunctBreak.Consonant && _conjunct == ConjunctBreak.Linker) // GB9c
                || (isPictograph && _pictograph == PictographState.Joiner), // GB11
        };
    }
}
