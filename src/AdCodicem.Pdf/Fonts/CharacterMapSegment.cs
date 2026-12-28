namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// A run of the character codes of a <c>cmap</c> subtable, and how each gives its glyph: through an array of glyph numbers in the
/// table, or from a number alone.
/// </summary>
/// <param name="First">The run's first code.</param>
/// <param name="Last">The run's last code, included.</param>
/// <param name="Delta">What is added to the number read from the array, modulo 65,536; without one, the glyph of <paramref name="First"/>.</param>
/// <param name="Glyphs">Where the array starts in the table, the glyph of <paramref name="First"/> first; -1 without one.</param>
/// <param name="Step">How many bytes a code takes in the array, or, without one, how many glyphs part a code's from the next: 0 where the codes share one.</param>
internal readonly record struct CharacterMapSegment(int First, int Last, int Delta, long Glyphs, int Step)
{
    /// <summary>Gives the glyph of <paramref name="code"/>, one of the run's; 0 for none, an entry past the table's end among them.</summary>
    public int GlyphOf(int code, ReadOnlySpan<byte> table)
    {
        long index = code - First;

        if (Glyphs < 0)
        {
            return (int)(Delta + (index * Step)) & 0xFFFF;
        }

        var at = Glyphs + (index * Step);
        var glyph = Step == 1 ? (table.Holds(at, 1) ? table[(int)at] : 0) : table.UInt16At(at);
        return glyph == 0 ? 0 : (glyph + Delta) & 0xFFFF;
    }

    /// <summary>Gives the part of the run from <paramref name="first"/> to <paramref name="last"/>.</summary>
    public CharacterMapSegment Part(int first, int last)
    {
        var skipped = (long)(first - First) * Step;
        return Glyphs < 0 ? this with { First = first, Last = last, Delta = (int)(Delta + skipped) } : this with { First = first, Last = last, Glyphs = Glyphs + skipped };
    }
}
