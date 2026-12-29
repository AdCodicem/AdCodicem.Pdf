using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Fonts.Registry;

/// <summary>The character map and the advances of a face, which any number of threads read at once.</summary>
/// <remarks>
/// They are read of the program when this is made, and nothing after: its source is closed by then, and what it holds of both tables
/// does not change.
/// </remarks>
internal sealed class FontMeasures
{
    /// <summary>The most glyphs looked at for one that has a width: a charstring may have to run for each.</summary>
    private const int MostTried = 256;

    private readonly PdfFontProgram _program;

    public FontMeasures(PdfFontProgram program, PdfFontFace face)
    {
        _program = program;
        HasBox = program.AdvanceOf(0) > 0 && program.BoxOf(0) is { Width: > 0, Height: > 0 };
        MissingWidth = WidthOf(0) is > 0 and var width ? width : SimpleText.BoxAdvance;
        SpaceGlyph = program.GlyphOf(' ');
        SpaceWidth = WidthOf(SpaceGlyph);
        FirstWideGlyph = SpaceGlyph != 0 && SpaceWidth > 0 ? SpaceGlyph : FindWide();
        DigitWidth = face.Coverage.Covers('0') ? WidthOf(program.GlyphOf('0')) : SpaceWidth;
        PeriodWidth = face.Coverage.Covers('.') ? WidthOf(program.GlyphOf('.')) : SpaceWidth;
        Size = program.Cost;
    }

    /// <summary>Gets how much memory this holds, in bytes: what was read of the font, at most.</summary>
    public long Size { get; }

    /// <summary>Gets a value indicating whether the face has a glyph that shows for a missing character.</summary>
    public bool HasBox { get; }

    /// <summary>Gets the glyph of the space; 0 where the face has none.</summary>
    public int SpaceGlyph { get; }

    /// <summary>Gets the first glyph that has a width, of those a font of any use starts with; 0 for none.</summary>
    public int FirstWideGlyph { get; }

    /// <summary>Gets how wide the box for a missing character is, in thousandths of the size.</summary>
    public int MissingWidth { get; }

    /// <summary>Gets how wide the space is, in thousandths of the size.</summary>
    public int SpaceWidth { get; }

    /// <summary>Gets how wide a digit is, in thousandths of the size.</summary>
    public int DigitWidth { get; }

    /// <summary>Gets how wide a period is, in thousandths of the size.</summary>
    public int PeriodWidth { get; }

    /// <summary>Gives the glyph that draws a character; 0 for none.</summary>
    /// <param name="codePoint">The character.</param>
    /// <param name="selector">The variation selector after it, or 0.</param>
    public int GlyphOf(int codePoint, int selector)
    {
        var glyph = selector == 0 ? 0 : _program.GlyphOf(codePoint, selector);
        return glyph != 0 ? glyph : _program.GlyphOf(codePoint);
    }

    /// <summary>Gives a glyph's advance as a font dictionary writes it, a whole number of thousandths: what a viewer advances by.</summary>
    public int WidthOf(int glyph) => (int)Math.Clamp(
        Math.Round(_program.AdvanceOf(glyph) * 1000d / _program.UnitsPerEm, MidpointRounding.AwayFromZero), int.MinValue, int.MaxValue);

    private int FindWide()
    {
        // A glyph the font lacks has no width.
        for (var glyph = 1; glyph < MostTried; glyph++)
        {
            if (WidthOf(glyph) > 0)
            {
                return glyph;
            }
        }

        return 0;
    }
}
