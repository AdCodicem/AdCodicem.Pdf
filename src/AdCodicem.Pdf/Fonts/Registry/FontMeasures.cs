namespace AdCodicem.Pdf.Fonts.Registry;

/// <summary>The character map and the advances of a face, which any number of threads read at once.</summary>
/// <remarks>
/// They are read of the program when this is made, and nothing after: its source is closed by then, and what it holds of both tables
/// does not change.
/// </remarks>
internal sealed class FontMeasures
{
    private readonly PdfFontProgram _program;

    public FontMeasures(PdfFontProgram program, PdfFontFace face)
    {
        _program = program;
        MissingWidth = WidthOf(0);
        SpaceWidth = WidthOf(program.GlyphOf(' '));
        DigitWidth = face.Coverage.Covers('0') ? WidthOf(program.GlyphOf('0')) : SpaceWidth;
        PeriodWidth = face.Coverage.Covers('.') ? WidthOf(program.GlyphOf('.')) : SpaceWidth;
        Size = program.Cost;
    }

    /// <summary>Gets how much memory this holds, in bytes: what was read of the font, at most.</summary>
    public long Size { get; }

    /// <summary>Gets how wide the box for a missing character is, in thousandths of the size.</summary>
    public int MissingWidth { get; }

    /// <summary>Gets how wide the space is, in thousandths of the size.</summary>
    public int SpaceWidth { get; }

    /// <summary>Gets how wide a digit is, in thousandths of the size.</summary>
    public int DigitWidth { get; }

    /// <summary>Gets how wide a period is, in thousandths of the size.</summary>
    public int PeriodWidth { get; }

    /// <summary>Gives how wide what draws a character is, in thousandths of the size.</summary>
    /// <param name="codePoint">The character.</param>
    /// <param name="selector">The variation selector after it, or 0.</param>
    public int WidthOf(int codePoint, int selector)
    {
        var glyph = selector == 0 ? 0 : _program.GlyphOf(codePoint, selector);
        return WidthOf(glyph != 0 ? glyph : _program.GlyphOf(codePoint));
    }

    /// <summary>Gives a glyph's advance as a font dictionary writes it, a whole number of thousandths: what a viewer advances by.</summary>
    private int WidthOf(int glyph) => (int)Math.Clamp(
        Math.Round(_program.AdvanceOf(glyph) * 1000d / _program.UnitsPerEm, MidpointRounding.AwayFromZero), int.MinValue, int.MaxValue);
}
