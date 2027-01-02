using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>An inline box that is open where a line starts, as each line it goes over whole has it; or the line itself, which all of them are in.</summary>
/// <param name="Outer">What it is in; null for the line.</param>
/// <param name="Box">The box; null for the line.</param>
/// <param name="Style">Its style.</param>
/// <param name="Font">Its font.</param>
/// <param name="Edges">What is around it on such a line: nothing on its left nor its right, unless its style has them on each.</param>
/// <param name="Ascent">How far up it goes with nothing in it, from where its letters stand.</param>
/// <param name="Descent">How far down.</param>
/// <param name="Decorations">The lines drawn with its text, and that of the boxes in it; null for none.</param>
internal sealed record OpenBox(OpenBox? Outer, InlineBox? Box, ComputedStyle Style, LineFont Font, InlineEdges Edges, double Ascent, double Descent, DecorationLevel? Decorations)
{
    /// <summary>Gets how many boxes it is in, and it: 0 for the line.</summary>
    public int Depth { get; } = Outer is null ? 0 : Outer.Depth + 1;

    /// <summary>Gets how far from its place in the line it is painted.</summary>
    public (LayoutUnit Left, LayoutUnit Top) Moved { get; init; }

    /// <summary>Gets what it takes of the line on the left of its content, with those it is in.</summary>
    public double Left { get; } = (Outer?.Left ?? 0) + Edges.Left;

    /// <summary>Gets what it takes on the right, with those it is in.</summary>
    public double Right { get; } = (Outer?.Right ?? 0) + Edges.Right;

    /// <summary>Gets what it takes before its content as that is read, with those it is in, each as its own is.</summary>
    public double Start { get; } = (Outer?.Start ?? 0) + Edges.StartOf(Style.IsRightToLeft);

    /// <summary>Gets what it takes after, with those it is in.</summary>
    public double End { get; } = (Outer?.End ?? 0) + Edges.EndOf(Style.IsRightToLeft);

    /// <summary>Gets whether it is put at the top or the bottom of the line.</summary>
    public bool IsWithLine { get; } = Outer is not null && VerticalAlignment.IsWithLine(Style);
}
