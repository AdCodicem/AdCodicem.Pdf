namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>The lines a box has drawn along its text, and those of the boxes around it, which go on over what is in it (CSS Text Decoration 3, section 2).</summary>
/// <remarks>A chain, not a list of its own for each box: a document may nest as many of them as boxes can be nested.</remarks>
/// <param name="Own">Those of the box.</param>
/// <param name="Outer">Those around it; null for none.</param>
internal sealed record DecorationLevel(IReadOnlyList<TextDecoration> Own, DecorationLevel? Outer)
{
    /// <summary>Gets or sets where the letters of the box stand, from those of the line, downward, in CSS pixels; known once all of the line is.</summary>
    public double Baseline { get; set; }

    /// <summary>Gives those a text has, in the order they are painted in: those of the outermost box first.</summary>
    /// <param name="baseline">Where the letters of the text stand, as <see cref="Baseline"/> has it.</param>
    /// <returns>The lines, from there.</returns>
    public IReadOnlyList<TextDecoration> From(double baseline)
    {
        var all = new List<TextDecoration>();

        for (var level = this; level is not null; level = level.Outer)
        {
            for (var index = level.Own.Count - 1; index >= 0; index--)
            {
                all.Add(level.Own[index] with { Top = level.Own[index].Top + level.Baseline - baseline });
            }
        }

        all.Reverse();

        return all;
    }
}
