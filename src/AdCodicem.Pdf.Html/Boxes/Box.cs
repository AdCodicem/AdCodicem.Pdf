using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>A box of the document, one in a flow of blocks or one in a line as a character is.</summary>
/// <param name="style">Its style.</param>
/// <param name="source">What it is of.</param>
internal closed class Box(ComputedStyle style, BoxSource source)
{
    /// <summary>Gets its style.</summary>
    internal ComputedStyle Style { get; } = style;

    /// <summary>Gets what it is of.</summary>
    internal BoxSource Source { get; } = source;

    /// <summary>
    /// Gets or sets the widths of its content that depend on nothing around it, null until they are asked for. They are kept since each box that fits its
    /// content asks for those of all that is in it, and is asked again by the one around: with what it is asked for each time, the cost would double at each level.
    /// </summary>
    internal IntrinsicSizes? Sizes { get; set; }
}

/// <summary>A box that holds blocks, or lines.</summary>
/// <param name="style">Its style.</param>
/// <param name="source">What it is of.</param>
/// <param name="kind">What it is to what is around it.</param>
/// <param name="content">What it holds.</param>
/// <param name="isClipped">Whether what goes out of it is cut, on the sides its style says.</param>
internal sealed class BlockBox(ComputedStyle style, BoxSource source, BlockKind kind, BlockContent content, bool isClipped = false) : Box(style, source)
{
    /// <summary>Gets what it is to what is around it.</summary>
    internal BlockKind Kind { get; } = kind;

    /// <summary>Gets whether what goes out of it is cut, on the sides its style says.</summary>
    internal bool IsClipped { get; } = isClipped;

    /// <summary>Gets what it holds.</summary>
    internal BlockContent Content { get; } = content;
}

/// <summary>A box whose content is not the document's text: an image. It is empty for now.</summary>
/// <param name="style">Its style.</param>
/// <param name="source">What it is of.</param>
internal sealed class ReplacedBox(ComputedStyle style, BoxSource source) : Box(style, source);
