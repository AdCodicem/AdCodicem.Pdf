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

    /// <summary>Gives whether the glyphs on each side of a place in the text are those each side alone is drawn by.</summary>
    /// <param name="place">The place, from the start of the text.</param>
    /// <returns>Whether they are; not within a cluster.</returns>
    public bool IsSafeToBreakAt(int place)
    {
        if (place <= 0 || place >= Run.Text.Length)
        {
            return true;
        }

        // Read from right to left, the cluster that starts there is on the left of the place.
        var glyphs = Run.Glyphs;
        var at = PlaceOf(place);
        at = at < glyphs.Length && glyphs[at].Cluster == place ? at : at - 1;

        return at >= 0 && glyphs[at].Cluster == place && !_joined[at];
    }

    /// <summary>Gives the same glyphs, as those of another text, which all of them draw.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The glyphs.</returns>
    public ShapedText As(string text)
    {
        var glyphs = Run.Glyphs.ToArray();

        foreach (ref var glyph in glyphs.AsSpan())
        {
            glyph = glyph with { Cluster = 0 };
        }

        return new ShapedText(new PdfGlyphRun(Run.Face, text, glyphs), _joined, Layout);
    }

    /// <summary>Gives the first place, from one on, where a part of the text with glyphs of its own starts.</summary>
    /// <param name="place">The place, from the start of the text.</param>
    /// <returns>The place; the end of the text where there is none.</returns>
    public int NextCluster(int place)
    {
        var glyphs = Run.Glyphs;
        var at = PlaceOf(place);
        at = glyphs.IsEmpty || glyphs[0].Cluster <= glyphs[^1].Cluster ? at : at - 1;

        return place <= 0 ? 0 : (uint)at < (uint)glyphs.Length ? glyphs[at].Cluster : Run.Text.Length;
    }

    /// <summary>Gives the glyphs of a part of the text, as they are: a cluster is of the part it starts in.</summary>
    /// <param name="start">Where the part starts, from the start of the text.</param>
    /// <param name="length">How long it is.</param>
    /// <returns>The glyphs.</returns>
    public ShapedText Slice(int start, int length)
    {
        var glyphs = Run.Glyphs;
        var (first, last) = (PlaceOf(start), PlaceOf(start + length));
        (first, last) = first <= last ? (first, last) : (last, first);
        var part = glyphs[first..last].ToArray();

        foreach (ref var glyph in part.AsSpan())
        {
            glyph = glyph with { Cluster = glyph.Cluster - start };
        }

        return new ShapedText(new PdfGlyphRun(Run.Face, Run.Text.Substring(start, length), part), _joined[first..last], Layout);
    }

    /// <summary>Gives the glyph, by its place in the run, that the clusters on the two sides of a place in the text are parted at.</summary>
    private int PlaceOf(int place)
    {
        var glyphs = Run.Glyphs;
        var (low, high) = (0, glyphs.Length);
        var ascends = glyphs.IsEmpty || glyphs[0].Cluster <= glyphs[^1].Cluster;

        while (low < high)
        {
            var middle = (low + high) >>> 1;
            (low, high) = glyphs[middle].Cluster < place == ascends ? (middle + 1, high) : (low, middle);
        }

        return low;
    }

    /// <summary>Gives the same glyphs, each as far from the next as a line has it.</summary>
    /// <param name="glyphs">The glyphs: these, but for their advances.</param>
    /// <returns>The glyphs.</returns>
    public ShapedText With(ReadOnlySpan<PdfGlyph> glyphs) => new(new PdfGlyphRun(Run.Face, Run.Text, glyphs), _joined, Layout);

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
