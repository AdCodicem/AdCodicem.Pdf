namespace AdCodicem.Pdf.Html.Layout;

/// <summary>The room a line of the margins has for how many pages there are.</summary>
/// <param name="total">What the room is for.</param>
/// <param name="reserved">The widest number there is room for, laid out.</param>
internal sealed class PageTotalFragment(PageTotal total, Fragment reserved)
    : Fragment(reserved.Width, reserved.Height, [new PlacedFragment(LayoutUnit.Zero, LayoutUnit.Zero, reserved)], reserved.FirstLine, isClosed: false)
{
    /// <summary>Gets what the room is for.</summary>
    internal PageTotal Total { get; } = total;
}
