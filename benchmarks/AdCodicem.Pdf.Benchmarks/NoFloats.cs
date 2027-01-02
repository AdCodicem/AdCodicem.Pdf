using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>The room of lines that no float is beside.</summary>
/// <param name="width">How wide it is, in pixels.</param>
internal sealed class NoFloats(int width) : ILineSpace
{
    public FloatRoom Find(LayoutUnit top, LayoutUnit height) => new(LayoutUnit.Zero, LayoutUnit.Of(width), Until: null, IsNarrowed: false);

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
