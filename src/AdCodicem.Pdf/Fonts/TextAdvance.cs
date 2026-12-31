namespace AdCodicem.Pdf.Fonts;

/// <summary>How far showing a string moves, apart from the spacing the text state adds (ISO 32000-1, 9.4.4).</summary>
/// <param name="Glyphs">The sum of its glyphs' displacements along the writing direction, for a font of size 1.</param>
/// <param name="Characters">How many characters it shows, each of which takes the character spacing.</param>
/// <param name="Spaces">How many of them are the single-byte code 32, which takes the word spacing.</param>
/// <param name="IsKnown">Whether the font says all of this; where it does not, it is a guess.</param>
internal readonly record struct TextAdvance(double Glyphs, long Characters, long Spaces, bool IsKnown);
