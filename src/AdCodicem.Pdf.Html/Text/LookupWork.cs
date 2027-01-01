namespace AdCodicem.Pdf.Html.Text;

/// <summary>What a lookup of a font, or all of them, have HarfBuzz do for a glyph at most.</summary>
/// <param name="Compared">How many glyphs are compared with what a rule asks for.</param>
/// <param name="Walked">How many times it may walk to an end of the text, over glyphs a lookup has it ignore.</param>
/// <param name="Added">How many glyphs are put beside it.</param>
/// <param name="Subtables">How many subtables it is looked for in.</param>
internal readonly record struct LookupWork(long Compared, long Walked = 0, long Added = 0, long Subtables = 0)
{
    /// <summary>How many glyphs are walked over in the time one is compared.</summary>
    private const double WalkedAsOne = 8;

    /// <summary>How many glyphs are compared in the time one is looked for in a subtable: some searches, far apart in memory for a large one.</summary>
    private const int ComparedForSubtable = 16;

    /// <summary>Adds what is done after.</summary>
    /// <param name="left">What is done first.</param>
    /// <param name="right">What is done after.</param>
    /// <returns>Both.</returns>
    public static LookupWork operator +(LookupWork left, LookupWork right) => new(left.Compared + right.Compared, left.Walked + right.Walked, left.Added + right.Added, left.Subtables + right.Subtables);

    /// <summary>Gives the most of each of two, of which one is done.</summary>
    /// <param name="left">One.</param>
    /// <param name="right">The other.</param>
    /// <returns>The most of each.</returns>
    public static LookupWork Max(LookupWork left, LookupWork right) =>
        new(Math.Max(left.Compared, right.Compared), Math.Max(left.Walked, right.Walked), Math.Max(left.Added, right.Added), Math.Max(left.Subtables, right.Subtables));

    /// <summary>Gives the work done for a text: a walk is as long as it.</summary>
    /// <param name="glyphs">How many glyphs it has.</param>
    /// <param name="ignorable">How many of its characters show nothing (<see cref="Unicode.UnicodeText.IsIgnorable"/>).</param>
    /// <returns>As many glyphs compared, about; a number with a fraction, which no font makes too large to hold.</returns>
    public double Over(double glyphs, double ignorable = 0) => (glyphs * (Compared + ((double)ComparedForSubtable * Subtables))) + (glyphs * glyphs * Walked / WalkedAsOne) + Across(glyphs, ignorable);

    /// <summary>Gives the work done across the characters that show nothing. Whatever its flag, a lookup looks past them for the next glyph, comparing each, and starts from them too: each time, as far as the text goes.</summary>
    /// <param name="glyphs">How many glyphs the text has.</param>
    /// <param name="ignorable">How many of its characters show nothing.</param>
    /// <returns>As many glyphs compared.</returns>
    public double Across(double glyphs, double ignorable) => glyphs * ignorable * Compared;
}
