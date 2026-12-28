namespace AdCodicem.Pdf.Fonts.Standard;

/// <summary>
/// The glyphs a standard font has: the twelve Latin fonts have the same 315, and the two fonts of symbols their own. A glyph is
/// a number, its place among them.
/// </summary>
internal enum StandardGlyphs
{
    /// <summary>The glyphs of Helvetica, Times and Courier.</summary>
    Latin,

    /// <summary>The glyphs of Symbol.</summary>
    Symbol,

    /// <summary>The glyphs of ZapfDingbats.</summary>
    Dingbats,
}
