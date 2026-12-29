using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Fonts.Registry;

/// <summary>Chooses the glyphs of a cluster in its face, a glyph a character: what measures a text and what draws it take them from here.</summary>
internal static class ClusterGlyphs
{
    /// <summary>Gives how wide a cluster is, in thousandths of the size, and adds the glyphs that draw it to a list.</summary>
    /// <param name="characters">Its characters.</param>
    /// <param name="cluster">The cluster.</param>
    /// <param name="measures">Its face's measures.</param>
    /// <param name="glyphs">The list, whose advances are in thousandths too; left out to measure alone.</param>
    public static double Add(ReadOnlySpan<char> characters, FontCluster cluster, FontMeasures measures, List<PdfGlyph>? glyphs = null)
    {
        var first = glyphs?.Count ?? 0;

        return cluster.Kind switch
        {
            FontClusterKind.Nothing => 0,
            FontClusterKind.Space => Take(measures.SpaceGlyph, measures.SpaceWidth, cluster.Start),
            FontClusterKind.WhiteSpace => Take(measures.SpaceGlyph, WidthOf(characters[^1]), cluster.Start),
            FontClusterKind.Missing => Take(0, measures.MissingWidth, cluster.Start),
            _ => AddCharacters(characters, cluster.Start),
        };

        double AddCharacters(ReadOnlySpan<char> characters, int start)
        {
            Span<int> room = stackalloc int[UnicodeComposition.Room];
            var coverage = cluster.Font.Face.Coverage;
            var parts = room[..FontResolver.ComposeFor(characters, coverage, room)];
            var width = 0d;

            for (var at = 0; at < characters.Length && parts.IsEmpty;)
            {
                var codePoint = UnicodeText.CodePointAt(characters, at, out var length);
                at += length;

                if (UnicodeText.IsIgnorable(codePoint))
                {
                    continue;
                }

                var next = at < characters.Length ? UnicodeText.CodePointAt(characters, at, out _) : 0;
                var glyph = measures.GlyphOf(codePoint, UnicodeText.IsVariationSelector(next) ? next : 0);

                if (glyph == 0)
                {
                    // The face has the letter and its accents apart, one of them at least: those met before are among them.
                    parts = room[..UnicodeComposition.TakeApart(characters, coverage, room)];
                    width = 0;
                    glyphs?.RemoveRange(first, glyphs.Count - first);
                    break;
                }

                width += TakeOne(codePoint, glyph, isOnLetter: width > 0, start);
            }

            foreach (var part in parts)
            {
                var glyph = measures.GlyphOf(part, 0);
                width += TakeOne(part, glyph, isOnLetter: width > 0, start);
            }

            return width;
        }

        // A mark a font gives a cell of its own is drawn back over its letter's, or halfway back for a tie, whose other letter follows. It
        // takes no room, as one the font gives no width.
        int TakeOne(int codePoint, int glyph, bool isOnLetter, int start)
        {
            var width = measures.WidthOf(glyph);

            if (width == 0 || !isOnLetter || !UnicodeComposition.IsOnLetter(codePoint))
            {
                return Take(glyph, width, start);
            }

            glyphs?.Add(new PdfGlyph(glyph, start, 0, OffsetX: UnicodeComposition.IsTie(codePoint) ? -(width / 2) : -width));
            return 0;
        }

        // What a layout adds up is what the font declares, whole numbers, and a white space drawn for another is made one too.
        int WidthOf(char space) =>
            (int)Math.Round(UnicodeText.WhiteSpaceWidth(space, measures.SpaceWidth, measures.DigitWidth, measures.PeriodWidth), MidpointRounding.AwayFromZero);

        int Take(int glyph, int width, int start)
        {
            glyphs?.Add(new PdfGlyph(glyph, start, width));
            return width;
        }
    }

    /// <summary>Tells whether the word spacing is added after a cluster: a white space, but for the no-break space, which a standard font has as a character of its own.</summary>
    public static bool IsSpace(ReadOnlySpan<char> characters, FontClusterKind kind) =>
        kind == FontClusterKind.Space || (kind != FontClusterKind.Nothing && UnicodeText.IsWhiteSpace(characters[^1]) && characters[^1] != '\u00A0');
}
