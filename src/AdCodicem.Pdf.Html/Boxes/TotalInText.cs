using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>How many pages there are, where the text of a document says so: what is around it is laid out with the number that was found the time before (ADR 39).</summary>
/// <param name="count">That number.</param>
/// <param name="capacity">How many places are kept at most.</param>
internal sealed class TotalInText(int count, int capacity)
{
    private readonly List<HtmlLocation> _places = [];

    private bool _isOfGroup;

    /// <summary>Gets the number the text says.</summary>
    internal int Count { get; } = count;

    /// <summary>Gets whether the text says it anywhere.</summary>
    internal bool IsAsked { get; private set; }

    /// <summary>Gets where it does, the first places alone: as many as a report may have.</summary>
    internal IReadOnlyList<HtmlLocation> Places => _places;

    /// <summary>Gives whether the text asks for the pages of a group for the first time.</summary>
    /// <returns>Whether it does.</returns>
    internal bool IsFirstOfGroup() => !_isOfGroup && (_isOfGroup = true);

    /// <summary>Says that the text has it.</summary>
    /// <param name="locate">Gives where.</param>
    internal void Ask(Func<HtmlLocation> locate)
    {
        IsAsked = true;

        if (_places.Count < capacity)
        {
            _places.Add(locate());
        }
    }
}
