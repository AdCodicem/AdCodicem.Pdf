using System.Globalization;
using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Fonts;

/// <summary>The glyphs the composite glyphs of a <c>glyf</c> table are made of: what a subset holds besides the glyphs asked for.</summary>
/// <remarks>
/// The walk is on a stack of its own and enters each glyph once, however often it is asked. The composite glyphs of a sound font share no
/// data, so that they are read to <see cref="GlyfTable.MostData"/> together: those past it, which only a <c>loca</c> that gives the same
/// data to many reaches, are drawn empty. A glyph that is a part of itself is reported, and what closes the cycle is drawn empty: FreeType
/// draws none of its glyphs.
/// </remarks>
/// <param name="table">The table.</param>
internal sealed class GlyfComponents(GlyfTable table)
{
    private readonly List<int> _found = [];
    private readonly WalkState[] _states = new WalkState[table.GlyphCount];
    private readonly bool[] _isFound = new bool[table.GlyphCount];
    private readonly bool[] _isCut = new bool[table.GlyphCount];
    private readonly Stack<(int Glyph, List<GlyfComponent> Parts, int Next)> _path = new();
    private long _unread = table.MostData;
    private bool _cycleReported;

    /// <summary>Where the walk stands with a glyph.</summary>
    private enum WalkState : byte
    {
        /// <summary>It has not met it.</summary>
        NotMet,

        /// <summary>It is reading what the glyph is made of: to meet it again is a cycle.</summary>
        Open,

        /// <summary>It has read all the glyph is made of.</summary>
        Read,
    }

    /// <summary>Gets the glyphs others are made of, each once, in the order they were met.</summary>
    public IReadOnlyList<int> Found => _found;

    /// <summary>Tells whether a glyph walked is made of <paramref name="glyph"/>.</summary>
    public bool IsFound(int glyph) => _isFound[glyph];

    /// <summary>Tells whether <paramref name="glyph"/> is drawn empty: it closes a cycle, or what it is made of was not read.</summary>
    public bool IsCut(int glyph) => _isCut[glyph];

    /// <summary>Walks what <paramref name="glyph"/> is made of, and what that is made of in turn.</summary>
    /// <param name="glyph">A glyph of the font.</param>
    public void Add(int glyph)
    {
        Enter(glyph);

        while (_path.TryPop(out var top))
        {
            if (top.Next == top.Parts.Count)
            {
                _states[top.Glyph] = WalkState.Read;
                continue;
            }

            _path.Push(top with { Next = top.Next + 1 });
            var part = top.Parts[top.Next].Glyph;

            if (!_isFound[part])
            {
                _isFound[part] = true;
                _found.Add(part);
            }

            if (_states[part] == WalkState.Open)
            {
                _isCut[top.Glyph] = true;
                ReportCycle(part);
            }

            Enter(part);
        }
    }

    private void Enter(int glyph)
    {
        if (_states[glyph] == WalkState.NotMet)
        {
            _states[glyph] = WalkState.Open;
            _path.Push((glyph, PartsOf(glyph), 0));
        }
    }

    private List<GlyfComponent> PartsOf(int glyph)
    {
        var parts = new List<GlyfComponent>();

        if (table.HeaderOf(glyph).Span.Int16At(0) >= 0)
        {
            return parts;
        }

        if (_unread < 0)
        {
            table.ReportMalformed(glyph, GlyfTable.SharedData);
            _isCut[glyph] = true;
            return parts;
        }

        var data = table.CompositeOf(glyph);
        var reader = new GlyfComponentReader(data.Span);
        _unread -= data.Length;

        while (reader.Next(out var part))
        {
            if (part.Glyph < table.GlyphCount)
            {
                parts.Add(part);
            }
            else
            {
                table.ReportMalformed(glyph, string.Create(CultureInfo.InvariantCulture, $"is made of glyph {part.Glyph}, which the font lacks; it is drawn without it"));
            }
        }

        if (reader.IsTruncated)
        {
            table.ReportMalformed(glyph, "ends before what it is made of does; the parts before are read");
        }

        return parts;
    }

    private void ReportCycle(int glyph)
    {
        if (!_cycleReported)
        {
            _cycleReported = true;
            table.Diagnostics.RecordWarning(PdfDiagnosticCode.FontProgramCompositeCycle, string.Create(
                CultureInfo.InvariantCulture, $"Glyph {glyph} of the font is a part of itself; it is not followed there, nor is any other such glyph."));
        }
    }
}
