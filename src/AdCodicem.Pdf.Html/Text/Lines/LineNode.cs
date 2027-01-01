using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>What is on a line while it is made: across, in CSS pixels from its left; up and down, from where its letters stand.</summary>
/// <param name="parent">The box it is in, by its place among what is on the line; its own for the line itself.</param>
internal closed class LineNode(int parent)
{
    /// <summary>Gets the box it is in, by its place among what is on the line.</summary>
    public int Parent { get; } = parent;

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
}

/// <summary>A text.</summary>
/// <param name="parent">The box it is in.</param>
/// <param name="run">Its glyphs.</param>
/// <param name="source">What it is of.</param>
internal sealed class TextNode(int parent, TextRun run, BoxSource source) : LineNode(parent)
{
    /// <summary>Gets its glyphs.</summary>
    public TextRun Run { get; } = run;

    /// <summary>Gets what it is of.</summary>
    public BoxSource Source { get; } = source;
}

/// <summary>A box that is in the line as a character is.</summary>
/// <param name="parent">The box it is in.</param>
/// <param name="atomic">The box.</param>
/// <param name="style">Its style.</param>
internal sealed class AtomicNode(int parent, LineAtomic atomic, ComputedStyle style) : LineNode(parent)
{
    /// <summary>Gets the box.</summary>
    public LineAtomic Atomic { get; } = atomic;

    /// <summary>Gets its style.</summary>
    public ComputedStyle Style { get; } = style;
}
