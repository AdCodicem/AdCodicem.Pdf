using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Fonts;

/// <summary>What running a glyph's charstring gives.</summary>
/// <param name="Width">The glyph's advance, in units of the font: the one read before a fault, or the default one.</param>
/// <param name="Fault">Why the charstring was not run to its end.</param>
/// <param name="Base">The glyph an accented glyph is composed of, whether or not it has a fault; 0 for one drawn whole.</param>
/// <param name="Accent">The accent of a composed glyph; 0 for one drawn whole.</param>
/// <param name="Depth">How many calls deep its subroutines go.</param>
/// <param name="Box">The smallest rectangle around the outline's points, those that bend its curves among them; null for a glyph without outline, or whose charstring has a fault.</param>
internal readonly record struct CharstringResult(double Width, CharstringFault Fault, int Base = 0, int Accent = 0, int Depth = 0, PdfRectangle? Box = null);
