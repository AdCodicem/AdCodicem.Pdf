using System.Globalization;
using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Fonts;

/// <summary>The TrueType outlines of a font: the data of each glyph in its <c>glyf</c> table, where its <c>loca</c> table places it.</summary>
/// <remarks>
/// A glyph's data is read when it is asked for, <c>glyf</c> never whole. What is wrong is reported in the font's diagnostics, once a font
/// for each kind.
/// </remarks>
internal sealed class GlyfTable
{
    /// <summary>
    /// The most read of a glyph whose end is misplaced, in bytes. No bound on a valid font, where every glyph has an end; it keeps a
    /// <c>loca</c> that goes back at each glyph from having the rest of the table read as many times.
    /// </summary>
    internal const int MaxUnendedLength = 65_536;

    private readonly Func<long, int, ReadOnlyMemory<byte>> _read;
    private readonly PdfDiagnostics _diagnostics;
    private readonly long _offset;
    private readonly long _length;
    private readonly bool _isCut;
    private readonly ReadOnlyMemory<byte> _locations;
    private readonly int _locationSize;
    private readonly int _glyphCount;
    private bool _malformedReported;

    /// <summary>Initializes the table, and reports the glyphs <paramref name="locations"/> misplaces.</summary>
    /// <param name="read">Reads a number of bytes at an offset of the font, or those there are.</param>
    /// <param name="table">Where <c>glyf</c> lies.</param>
    /// <param name="held">How much of the font can be read.</param>
    /// <param name="isCut">Whether a guard, rather than the font's end, stops the reading there: what lies past it is not the font's damage.</param>
    /// <param name="locations">The <c>loca</c> table.</param>
    /// <param name="hasLongOffsets">Whether its offsets have 32 bits, rather than being halves of offsets on 16.</param>
    /// <param name="glyphCount">How many glyphs the font has.</param>
    /// <param name="diagnostics">Where what is wrong is reported.</param>
    public GlyfTable(
        Func<long, int, ReadOnlyMemory<byte>> read,
        FontTableRecord table,
        long held,
        bool isCut,
        ReadOnlyMemory<byte> locations,
        bool hasLongOffsets,
        int glyphCount,
        PdfDiagnostics diagnostics)
    {
        _read = read;
        _offset = table.Offset;
        _length = Math.Clamp(held - table.Offset, 0, table.Length);
        _isCut = isCut;
        _locations = locations;
        _locationSize = hasLongOffsets ? 4 : 2;
        _glyphCount = glyphCount;
        _diagnostics = diagnostics;

        if (!isCut && !locations.IsEmpty && LocationCount <= glyphCount)
        {
            _diagnostics.RecordWarning(PdfDiagnosticCode.FontProgramTableTruncated, string.Create(
                CultureInfo.InvariantCulture, $"The font has {glyphCount} glyphs, and its loca table places {Math.Max(0, LocationCount - 1)}; the others are taken as empty."));
        }

        var (misplaced, first) = (0, 0);

        for (var glyph = 0; glyph < glyphCount && !isCut; glyph++)
        {
            if (!TryPlace(glyph, out _, out _) && misplaced++ == 0)
            {
                first = glyph;
            }
        }

        if (misplaced > 0)
        {
            _diagnostics.RecordWarning(PdfDiagnosticCode.FontProgramGlyphMalformed, string.Create(
                CultureInfo.InvariantCulture,
                $"The font's loca table places {misplaced} glyphs backward or past the end of its glyf table, glyph {first} the first; one that ends before it starts, or the last, is read from its start, and the others are taken as empty."));
        }
    }

    /// <summary>
    /// Gets the most data the glyphs of a font have together, each counted once: what <c>glyf</c> holds, as those of a sound font lie
    /// apart, and one misplaced glyph.
    /// </summary>
    public long MostData => _length + MaxUnendedLength;

    /// <summary>Gets how many glyphs the font has.</summary>
    public int GlyphCount => _glyphCount;

    /// <summary>Gets where what is wrong with the font is reported.</summary>
    public PdfDiagnostics Diagnostics => _diagnostics;

    /// <summary>What is wrong with a glyph met once <see cref="MostData"/> was read, for <see cref="ReportMalformed"/>.</summary>
    public const string SharedData = "shares its data with others, which together have more than its glyf table; it is taken as empty";

    private int LocationCount => _locations.Length / _locationSize;

    /// <summary>Gives the data of <paramref name="glyph"/>: empty for one without outline, one the font lacks or misplaces, or one cut within its header.</summary>
    public ReadOnlyMemory<byte> DataOf(int glyph) => Read(glyph, int.MaxValue);

    /// <summary>Gives what the data of <paramref name="glyph"/> starts with, how many contours it has and its box: empty where <see cref="DataOf"/> is.</summary>
    public ReadOnlyMemory<byte> HeaderOf(int glyph) => Read(glyph, GlyfComponentReader.HeaderLength);

    private ReadOnlyMemory<byte> Read(int glyph, int most)
    {
        _ = TryPlace(glyph, out var start, out var length);

        if (length == 0)
        {
            return default;
        }

        var data = _read(_offset + start, Math.Min(length, most));

        if (data.Length >= GlyfComponentReader.HeaderLength)
        {
            return data;
        }

        ReportMalformed(glyph, "ends within its header; it is taken as empty");
        return default;
    }

    /// <summary>Gives how long the data of <paramref name="glyph"/> is: 0 where <see cref="DataOf"/> gives none.</summary>
    public int LengthOf(int glyph)
    {
        _ = TryPlace(glyph, out _, out var length);
        return length;
    }

    /// <summary>
    /// Gives the data of a composite glyph as far as what it is made of and its instructions go: a misplaced glyph has all that follows it in
    /// the table, of which the bytes past its own are not read.
    /// </summary>
    public ReadOnlyMemory<byte> CompositeOf(int glyph)
    {
        for (var most = 256; ; most = (int)Math.Min(4L * most, int.MaxValue))
        {
            var data = Read(glyph, most);
            var reader = new GlyfComponentReader(data.Span);

            while (reader.Next(out _))
            {
            }

            if (data.Length < most || most == int.MaxValue || (!reader.IsTruncated && reader.End <= data.Length))
            {
                return data[..Math.Min(reader.End, data.Length)];
            }
        }
    }

    /// <summary>
    /// Gives where a glyph's data lies in <c>glyf</c>; false for one the font lacks, or that its offsets place backward or past the end.
    /// </summary>
    /// <remarks>
    /// Of a misplaced glyph, what FreeType reads is read: one that ends before it starts, or the last one where it ends past the table, goes
    /// from its start to the table's end. A producer in use writes 0 as the last offset, which the last glyph would be lost to.
    /// </remarks>
    private bool TryPlace(int glyph, out long start, out int length)
    {
        (start, length) = (0, 0);

        if ((uint)glyph >= (uint)_glyphCount)
        {
            return false;
        }

        // Past the offsets there are, a glyph is empty, as the report of a loca too short says; the last one has its start alone.
        if (glyph + 1 >= LocationCount)
        {
            return true;
        }

        start = LocationAt(glyph);
        var end = LocationAt(glyph + 1);

        if (start <= end && end <= _length)
        {
            length = (int)Math.Min(end - start, int.MaxValue);
            return true;
        }

        if (end < start || (glyph == _glyphCount - 1 && !_isCut))
        {
            length = (int)Math.Clamp(_length - start, 0, MaxUnendedLength);
        }

        return false;
    }

    private long LocationAt(int index) =>
        _locationSize == 4 ? _locations.Span.UInt32At(4L * index) : 2L * _locations.Span.UInt16At(2L * index);

    /// <summary>Reports the first glyph whose data does not hold together, but of a font the guard cut: what it left unread may be why.</summary>
    public void ReportMalformed(int glyph, string problem)
    {
        if (!_isCut && !_malformedReported)
        {
            _malformedReported = true;
            _diagnostics.RecordWarning(PdfDiagnosticCode.FontProgramGlyphMalformed, string.Create(
                CultureInfo.InvariantCulture, $"Glyph {glyph} of the font {problem}. No other such glyph is reported."));
        }
    }
}
