namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Where the height of an item comes from: a flexible box or a grid lays it out once to know what it takes, and once more where it gives it another.</summary>
internal closed record ItemHeight
{
    /// <summary>The one its style asks for, or that of what it holds.</summary>
    internal static readonly ItemHeight OfStyle = new StyledHeight();

    /// <summary>That of what it holds, whatever its style asks for and holds it to.</summary>
    internal static readonly ItemHeight OfContent = new ContentHeight();
}

/// <summary>The height a style asks for, or that of the content.</summary>
internal sealed record StyledHeight : ItemHeight;

/// <summary>The height of the content.</summary>
internal sealed record ContentHeight : ItemHeight;

/// <summary>A height that what an item is in gives it.</summary>
/// <param name="Height">The height, the border in.</param>
/// <param name="IsDefinite">Whether shares of it, in the item, are of it (CSS Flexible Box Layout 1, section 9.8).</param>
internal sealed record GivenHeight(LayoutUnit Height, bool IsDefinite) : ItemHeight;
