using System.Runtime.InteropServices;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>Spreads what is on a line until it fills it (CSS Text 4, section 7.5): used for one line after the other.</summary>
/// <remarks>
/// What is added is part of how far the next glyph is from the one before it, which a page writes with <c>TJ</c>: a space is drawn all the same, and read.
/// </remarks>
/// <param name="text">The text the lines are of.</param>
internal sealed class LineJustifier(LineText text)
{
    /// <summary>Where there is more, each time after something: what, by its place on the line, and the glyph of it, which is the last of a character; -1 for a box.</summary>
    private readonly List<(int Node, int Glyph)> _gaps = [];

    private readonly List<PdfGlyph> _glyphs = [];
    private readonly List<double> _after = [];

    /// <summary>Spreads a line.</summary>
    /// <param name="nodes">What is on it, in the order it is drawn in, each after the box it is in, and where it is.</param>
    /// <param name="from">Where what may be spread starts in the text: nothing before a tab is, which would be no more where the others are.</param>
    /// <param name="to">Where it ends: the white space at the end of a line stays as it is.</param>
    /// <param name="room">How much there is to add, in CSS pixels.</param>
    /// <returns>How much was added: nothing where the line has nowhere to be spread.</returns>
    public double Spread(List<LineNode> nodes, int from, int to, double room)
    {
        _gaps.Clear();
        Find(nodes, from, to);

        if (_gaps.Count == 0)
        {
            return 0;
        }

        _after.Clear();
        var (added, gap) = (0d, 0);

        for (var index = 0; index < nodes.Count; index++)
        {
            var node = nodes[index];
            node.Left += added;

            if (gap < _gaps.Count && _gaps[gap] is var (at, glyph) && at == index)
            {
                if (node is TextNode written)
                {
                    added = Spread(written, index, ref gap, room, added);
                }
                else
                {
                    node.Right += added;
                    gap++;
                    added = room * gap / _gaps.Count;
                    _after.Add(added);
                    continue;
                }
            }

            node.Right += node is BoxNode ? 0 : added;
            _after.Add(added);
        }

        // A box ends after the last thing in it.
        for (var index = nodes.Count - 1; index >= 0; index--)
        {
            var node = nodes[index];
            node.Right += node is BoxNode ? _after[index] : 0;
            _after[node.Parent] = Math.Max(_after[node.Parent], _after[index]);
        }

        return added;
    }

    /// <summary>Gives whether a character is spread from those beside it in a text whose words are not all parted by spaces: one of Chinese or of Japanese, and what goes with them.</summary>
    /// <remarks>Korean parts its words, and the signs and the pictures that are as wide, before the radicals or in the blocks of emoji, go with the text around them.</remarks>
    internal static bool IsIdeographic(int codePoint)
    {
        if (codePoint is < 0x2E80 or (>= 0x3130 and <= 0x318F) or (>= 0xFFA0 and <= 0xFFDC) or (>= 0x1F000 and < 0x20000))
        {
            return false;
        }

        var (kind, traits) = LineBreakReader.PropertyOf(codePoint);

        return (traits & LineBreakTraits.EastAsian) != 0
            && kind is not (LineBreakClass.JL or LineBreakClass.JV or LineBreakClass.JT or LineBreakClass.H2 or LineBreakClass.H3);
    }

    /// <summary>Finds where the line may be spread.</summary>
    private void Find(List<LineNode> nodes, int from, int to)
    {
        var last = default(Unit?);

        for (var index = 1; index < nodes.Count; index++)
        {
            switch (nodes[index])
            {
                case TextNode { IsOfText: true, Run: { Size: > 0 } run }:
                    Find(nodes, index, run, from, to, ref last);
                    break;

                case AtomicNode { Place: var place } when place < from:
                    last = null;
                    break;

                case AtomicNode { Place: var place }:
                    Meet(nodes, new Unit(index, -1, place, default), ref last);
                    break;

                // What the lines write is of the word before it.
                case TextNode { IsOfText: false }:
                    last = null;
                    break;
            }
        }
    }

    private void Find(List<LineNode> nodes, int index, TextRun run, int from, int to, ref Unit? last)
    {
        var glyphs = run.Shaped.Run.Glyphs;
        var joins = ScriptRuns.Joins(run.Settings.Script) ? UnitTraits.Joins : UnitTraits.None;

        for (var first = 0; first < glyphs.Length;)
        {
            var next = first + 1;

            while (next < glyphs.Length && glyphs[next].Cluster == glyphs[first].Cluster)
            {
                next++;
            }

            var place = run.Start + glyphs[first].Cluster;
            var letters = GlyphRunText.TextOf(run.Shaped.Run, first, next);

            if (place < from || place >= to)
            {
                last = null;
            }
            else if (ShapedFace.CountIgnorable(letters) < letters.Length)
            {
                var traits = joins
                    | (letters[0] is ' ' or '\u00A0' ? UnitTraits.Space : UnitTraits.None)
                    | (IsIdeographic(Unicode.UnicodeText.CodePointAt(letters, 0, out _)) ? UnitTraits.Ideographic : UnitTraits.None);
                Meet(nodes, new Unit(index, next - 1, place, traits), ref last);
            }

            first = next;
        }
    }

    /// <summary>Takes what comes next on the line, and sees whether there may be more between it and what is before.</summary>
    private void Meet(List<LineNode> nodes, in Unit unit, ref Unit? last)
    {
        // What comes right after something on the line is in the innermost box that has both.
        if (last is { } before && !before.Is(UnitTraits.Space) && IsParted(before, unit) && ((BoxNode)nodes[nodes[before.Node + (before.Node == unit.Node ? 0 : 1)].Parent]).Style.Text.TextJustify switch
        {
            Keyword.InterCharacter => !before.Is(UnitTraits.Joins),
            Keyword.Auto => before.Is(UnitTraits.Ideographic) || unit.Is(UnitTraits.Ideographic),
            _ => false,
        })
        {
            _gaps.Add((before.Node, before.Glyph));
        }

        if (unit.Is(UnitTraits.Space) && ((BoxNode)nodes[nodes[unit.Node].Parent]).Style.Text.TextJustify != Keyword.None)
        {
            _gaps.Add((unit.Node, unit.Glyph));
        }

        last = unit;
    }

    /// <summary>Gives whether two things are not of what a reader sees as one character.</summary>
    private bool IsParted(in Unit one, in Unit other) => one.Node != other.Node || (text.Marks[Math.Max(one.Place, other.Place) - 1] & LineMarks.ClusterEnd) != 0;

    /// <summary>Spreads a text; gives how much is added to the line up to its end.</summary>
    private double Spread(TextNode node, int index, ref int gap, double room, double added)
    {
        var run = node.Run;
        var toPixels = run.Size / run.Shaped.Run.Face.UnitsPerEm;
        _glyphs.Clear();
        _glyphs.AddRange(run.Shaped.Run.Glyphs);
        var glyphs = CollectionsMarshal.AsSpan(_glyphs);

        for (; gap < _gaps.Count && _gaps[gap].Node == index; gap++)
        {
            // Each is a whole number of units of the face, and what one loses the next has.
            ref var glyph = ref glyphs[_gaps[gap].Glyph];
            var advance = ShapedFace.Bounded(glyph.Advance + (((room * (gap + 1) / _gaps.Count) - added) / toPixels));
            added += (advance - glyph.Advance) * toPixels;
            glyph = glyph with { Advance = advance };
        }

        node.Run = run with { Shaped = run.Shaped.With(glyphs) };

        return added;
    }

    /// <summary>What a character is to those beside it.</summary>
    [Flags]
    private enum UnitTraits
    {
        None = 0,

        /// <summary>It parts two words.</summary>
        Space = 1,

        /// <summary>It is of a script whose letters join.</summary>
        Joins = 2,

        /// <summary>It is spread from others though no space is between them.</summary>
        Ideographic = 4,
    }

    /// <summary>A character that is drawn, or a box among the words.</summary>
    /// <param name="Node">What it is in, or it, by its place on the line.</param>
    /// <param name="Glyph">Its last glyph; -1 for a box.</param>
    /// <param name="Place">Where it is in the text.</param>
    /// <param name="Traits">What it is to those beside it.</param>
    private readonly record struct Unit(int Node, int Glyph, int Place, UnitTraits Traits)
    {
        public bool Is(UnitTraits trait) => (Traits & trait) != 0;
    }
}
