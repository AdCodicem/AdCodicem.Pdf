namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>The lines a box has drawn along its text, and those of the boxes around it, which go on over what is in it (CSS Text Decoration 3, section 2).</summary>
/// <remarks>A chain, not a list of its own for each box: a document may nest as many of them as boxes can be nested.</remarks>
/// <param name="Own">Those of the box.</param>
/// <param name="Outer">Those around it; null for none.</param>
internal sealed record DecorationLevel(IReadOnlyList<TextDecoration> Own, DecorationLevel? Outer)
{
    /// <summary>Gets how deep the box is, where it goes over the whole of a line: the same level is then that of many lines, each of which knows where it is. 0 otherwise.</summary>
    public int Depth { get; init; }

    /// <summary>Gets or sets where the letters of the box stand, from those of the line, downward, in CSS pixels; known once all of the line is, and not here where it goes over the whole of it.</summary>
    public double Baseline { get; set; }

    /// <summary>Gives those a text has, in the order they are painted in: those of the outermost box first.</summary>
    /// <param name="baseline">Where the letters of the text stand, as <see cref="Baseline"/> has it.</param>
    /// <param name="heights">Where the boxes that go over the whole of the line are; null where none does.</param>
    /// <returns>The lines, from there.</returns>
    public IReadOnlyList<TextDecoration> From(double baseline, OpenHeights? heights)
    {
        var all = new List<TextDecoration>();
        var levels = heights?.Find();

        for (var level = this; level is not null; level = level.Outer)
        {
            var stands = level.Depth == 0 ? level.Baseline : levels![level.Depth].Shift;

            for (var index = level.Own.Count - 1; index >= 0; index--)
            {
                all.Add(level.Own[index] with { Top = level.Own[index].Top + stands - baseline });
            }
        }

        all.Reverse();

        return all;
    }
}
