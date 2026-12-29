using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>A font's outlines, by the kind a test knows them to be of.</summary>
internal static class FontProgramExtensions
{
    extension(PdfFontProgram program)
    {
        /// <summary>Gets the font's TrueType outlines, which it has.</summary>
        public GlyfTable Glyphs => program.Outlines is GlyfTable glyphs ? glyphs : throw new InvalidOperationException("The font has no TrueType outlines.");

        /// <summary>Gets the font's CFF outlines, which it has.</summary>
        public CffFont Cff => program.Outlines is CffFont font ? font : throw new InvalidOperationException("The font has no CFF outlines.");

        /// <summary>Gets how many bytes the glyphs of a subset of a CFF font may run in all.</summary>
        public long SubsetWork => program.SubsetWorkOf(program.Cff);

        /// <summary>Runs the charstring of a glyph of a CFF font.</summary>
        public CharstringResult RunCharstring(int glyph, CffSubroutineUse? use = null, CharstringWriter? path = null) =>
            program.RunCharstring(program.Cff, glyph, use, path);
    }
}
