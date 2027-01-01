using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What <c>break-before</c> and <c>break-after</c> ask of a place between two blocks, as far as pages go (CSS Fragmentation 3, section 3.1). In the order of what wins.</summary>
internal enum BreakValue
{
    /// <summary>Nothing. What is said of columns and of regions is nothing here.</summary>
    Auto,

    /// <summary>No page ends there, if that can be.</summary>
    Avoid,

    /// <summary>A page ends there.</summary>
    Page,

    /// <summary>A page ends there, and what comes after is on a page of the left.</summary>
    Left,

    /// <summary>A page ends there, and what comes after is on a page of the right.</summary>
    Right,
}

/// <summary>Reads and combines what is asked of a place between two blocks.</summary>
internal static class BreakValues
{
    /// <summary>Reads a value.</summary>
    /// <param name="value">What <c>break-before</c> or <c>break-after</c> says.</param>
    /// <param name="isRightToLeft">Whether the pages go from right to left: <c>recto</c> is then on the left.</param>
    /// <returns>What it asks.</returns>
    internal static BreakValue Of(Keyword value, bool isRightToLeft) => value switch
    {
        Keyword.Avoid or Keyword.AvoidPage => BreakValue.Avoid,
        Keyword.Always or Keyword.All or Keyword.Page => BreakValue.Page,
        Keyword.Left => BreakValue.Left,
        Keyword.Right => BreakValue.Right,
        Keyword.Recto => isRightToLeft ? BreakValue.Left : BreakValue.Right,
        Keyword.Verso => isRightToLeft ? BreakValue.Right : BreakValue.Left,
        _ => BreakValue.Auto,
    };

    /// <summary>Combines what two boxes ask of one place (section 4.3): a break wins over none, and of two sides, that of the last box.</summary>
    /// <param name="earlier">What the box that comes first asks.</param>
    /// <param name="later">What the other asks.</param>
    /// <returns>Both.</returns>
    internal static BreakValue Combine(BreakValue earlier, BreakValue later) => later >= BreakValue.Left || later > earlier ? later : earlier;
}
