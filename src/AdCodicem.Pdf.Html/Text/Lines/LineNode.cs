using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>What is on a line while it is made: across, in CSS pixels from its left; up and down, from where its letters stand.</summary>
/// <param name="parent">The box it is in, by its place among what is on the line; its own for the line itself.</param>
internal closed class LineNode(int parent)
{
    /// <summary>Gets or sets the box it is in, by its place among what is on the line.</summary>
    public int Parent { get; set; } = parent;

    /// <summary>Gets or sets its level, which says where it is drawn among the others (UAX #9); that of a box is of no matter while something is in it.</summary>
    public byte Level { get; set; }

    /// <summary>Gets or sets where its left is.</summary>
    public double Left { get; set; }

    /// <summary>Gets or sets where its right is.</summary>
    public double Right { get; set; }

    /// <summary>Gets or sets how far down from where the letters around it stand its own do.</summary>
    public double Shift { get; set; }
}

/// <summary>An inline box, or the line itself, which is as one in the style of its block (CSS 2.2, section 10.8.1).</summary>
/// <param name="parent">The box it is in.</param>
/// <param name="box">The box; null for the line.</param>
/// <param name="style">Its style.</param>
/// <param name="font">Its font.</param>
/// <param name="edges">What is around it on this line.</param>
/// <param name="decorations">The lines drawn with its text, and that of the boxes in it.</param>
internal sealed class BoxNode(int parent, InlineBox? box, ComputedStyle style, LineFont font, InlineEdges edges, DecorationLevel? decorations) : LineNode(parent)
{
    /// <summary>Gets the box; null for the line.</summary>
    public InlineBox? Box { get; } = box;

    /// <summary>Gets its style.</summary>
    public ComputedStyle Style { get; } = style;

    /// <summary>Gets its font.</summary>
    public LineFont Font { get; } = font;

    /// <summary>Gets or sets what is around it on this line.</summary>
    public InlineEdges Edges { get; set; } = edges;

    /// <summary>Gets the lines drawn with its text, and that of the boxes in it; null for none.</summary>
    public DecorationLevel? Decorations { get; } = decorations;

    /// <summary>Gets what the line, and the innermost box that goes over the whole of it, are on every line; null for another box.</summary>
    public OpenBox? Open { get; init; }

    /// <summary>Gets or sets how far up what is aligned with it goes, and it.</summary>
    public double Ascent { get; set; }

    /// <summary>Gets or sets how far down.</summary>
    public double Descent { get; set; }

    /// <summary>Gets or sets a value indicating whether the end of the line takes a part of it away.</summary>
    public bool IsCut { get; set; }

    /// <summary>Gives a part of it, which is beside another on the line once both are in the order they are drawn in.</summary>
    /// <param name="edges">What is around the part.</param>
    /// <returns>The part, as far up and down.</returns>
    public BoxNode PartWith(in InlineEdges edges) => new(Parent, Box, Style, Font, edges, Decorations) { Open = Open, Ascent = Ascent, Descent = Descent, Shift = Shift };
}

/// <summary>A text.</summary>
/// <param name="parent">The box it is in.</param>
/// <param name="run">Its glyphs.</param>
/// <param name="source">What it is of.</param>
internal sealed class TextNode(int parent, TextRun run, BoxSource source) : LineNode(parent)
{
    /// <summary>Gets or sets its glyphs.</summary>
    public TextRun Run { get; set; } = run;

    /// <summary>Gets a value indicating whether its glyphs are those of the text of the line, which may be shown in part: a tab is not, nor what is written at the end of the line.</summary>
    public bool IsOfText { get; init; }

    /// <summary>Gets what it is of.</summary>
    public BoxSource Source { get; } = source;
}

/// <summary>A box that is in the line as a character is.</summary>
/// <param name="parent">The box it is in.</param>
/// <param name="atomic">The box.</param>
/// <param name="style">Its style.</param>
/// <param name="place">Where it is in the text.</param>
internal sealed class AtomicNode(int parent, LineAtomic atomic, ComputedStyle style, int place) : LineNode(parent)
{
    /// <summary>Gets where it is in the text.</summary>
    public int Place { get; } = place;

    /// <summary>Gets the box.</summary>
    public LineAtomic Atomic { get; } = atomic;

    /// <summary>Gets its style.</summary>
    public ComputedStyle Style { get; } = style;
}

/// <summary>The place, in the line, of a box that is out of the flow: it takes no room, and is no part of the line.</summary>
/// <param name="parent">The inline box it is in.</param>
/// <param name="item">The box, by its place among the items of the text.</param>
internal sealed class AsideNode(int parent, int item) : LineNode(parent)
{
    /// <summary>Gets the box, by its place among the items of the text.</summary>
    public int Item { get; } = item;

    /// <summary>Gets or sets how far from their place in the line the inline boxes it is in are painted; null where it is in what the line does not show.</summary>
    public (LayoutUnit Left, LayoutUnit Top)? Moved { get; set; }
}
