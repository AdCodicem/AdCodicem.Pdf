using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>The glyphs of a text, whatever its size. Immutable.</summary>
internal sealed class ShapedText
{
    private readonly bool[] _joined;

    /// <summary>Makes a shaped text.</summary>
    /// <param name="run">The glyphs.</param>
    /// <param name="joined">For each, whether a line cannot end before its cluster without the text being shaped again; the array is this one's from then on.</param>
    /// <param name="layout">What became of the face's tables of layout.</param>
    public ShapedText(PdfGlyphRun run, bool[] joined, LayoutUse layout)
    {
        Layout = layout;
        Run = run;
        _joined = joined;

        var last = -1;

        foreach (var glyph in run.Glyphs)
        {
            Advance += glyph.Advance;
            ClusterCount += glyph.Cluster == last ? 0 : 1;
            last = glyph.Cluster;
        }
    }

    /// <summary>Gets the glyphs, from left to right, and the text they draw.</summary>
    public PdfGlyphRun Run { get; }

    /// <summary>Gets what became of the face's tables of layout.</summary>
    public LayoutUse Layout { get; }

    /// <summary>Gets how far they go, in units of the face.</summary>
    public long Advance { get; }

    /// <summary>Gets how many clusters they draw, each with what is added between letters after it.</summary>
    public int ClusterCount { get; }

    /// <summary>
    /// Gives whether the text drawn on each side of a glyph's cluster is not what shaping each side alone gives: a ligature, a kerning or a joined letter is
    /// across the cluster's start. A line that ends there is shaped again.
    /// </summary>
    /// <param name="glyph">The glyph, by its place in the run.</param>
    /// <returns>Whether it is.</returns>
    public bool IsUnsafeToBreakBefore(int glyph) => _joined[glyph];

    /// <summary>Gives the same glyphs, with more after each space, and without what is added between letters after what shows nothing.</summary>
    /// <param name="word">How much more there is after a space, in units of the face.</param>
    /// <param name="letter">How much is added after each cluster, in the same.</param>
    /// <returns>The glyphs; these where nothing changes.</returns>
    public ShapedText Spread(double word, double letter)
    {
        PdfGlyph[]? spread = null;
        var glyphs = Run.Glyphs;

        for (var first = 0; first < glyphs.Length;)
        {
            var next = first + 1;

            while (next < glyphs.Length && glyphs[next].Cluster == glyphs[first].Cluster)
            {
                next++;
            }

            var text = GlyphRunText.TextOf(Run, first, next);
            var spacing = text[0] is ' ' or '\u00A0' ? word : letter != 0 && ShapedFace.CountIgnorable(text) == text.Length ? -letter : 0;

            if (spacing != 0)
            {
                // A cluster of several glyphs has it once.
                spread ??= glyphs.ToArray();
                spread[next - 1] = spread[next - 1] with { Advance = ShapedFace.Bounded(spread[next - 1].Advance + spacing) };
            }

            first = next;
        }

        return spread is null ? this : new ShapedText(new PdfGlyphRun(Run.Face, Run.Text, spread), _joined, Layout);
    }
}
