using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>The room of lines that no float is beside.</summary>
internal sealed class NoFloats(LayoutUnit width) : ILineSpace
{
    public FloatRoom Find(LayoutUnit top, LayoutUnit height) => new(LayoutUnit.Zero, width, Until: null, IsNarrowed: false);

    public LayoutUnit WidthOf(InlineAside aside) => LayoutUnit.Zero;

    public bool HasFloatsFrom(LayoutUnit top) => true;

    public void Place(InlineAside aside, LayoutUnit top, LayoutUnit left)
    {
    }

    public LayoutUnit Clear(Keyword sides, LayoutUnit top) => top;

    public void End(LayoutUnit top)
    {
    }
}

/// <summary>Asks for lines that no float is beside.</summary>
internal static class NoFloatsExtensions
{
    internal static IEnumerable<PlacedLine> LayOut(this IInlineLayout lines, InlineContent content, InlinePlace from, ContainingBlock around, BlockLayout boxes) =>
        lines.LayOut(content, from, around, new NoFloats(around.Width), boxes);
}
