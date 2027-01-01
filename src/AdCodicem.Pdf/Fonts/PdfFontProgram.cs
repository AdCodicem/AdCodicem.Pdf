using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// One face of an sfnt font — TrueType or OpenType, alone or in a collection —, or a CFF font alone, read from a source where it lies: its
/// directory and its metrics when it is opened, its advances, its character maps and what its glyphs need on first use, no other table.
/// </summary>
/// <remarks>
/// <para>
/// Everything in it is hostile. What is wrong with a font is reported under a <c>font-program.*</c> code and what can be read is
/// read; only a source that holds no font at all throws, or one shorter than when it was opened, and a face whose first twelve bytes the guard leaves out. A program serves one thread at a time, and leaves its source open.
/// </para>
/// <para>
/// A report has no position: a font's offsets count from its own start, not the document's, and are in the message.
/// </para>
/// </remarks>
internal sealed class PdfFontProgram
{
    /// <summary>What a face without a sound <c>head</c> table is measured in, as PDF's own glyph space is.</summary>
    private const int DefaultUnitsPerEm = 1000;

    /// <summary>The longest <c>hmtx</c> that says something: an advance and a bearing for each of the 65,535 glyphs a font may have.</summary>
    private const int MaxMetricsLength = 4 * 65_535;

    /// <summary>The longest <c>name</c> table that says something: 65,535 records, and what 16-bit offsets and lengths reach past them.</summary>
    private const int MaxNamesLength = 6 + (12 * 65_535) + (3 * 65_536);

    /// <summary>The longest <c>loca</c> that says something: an offset for each of the 65,535 glyphs a font may have, and the last one's end.</summary>
    private const int MaxLocationsLength = 4 * 65_536;

    /// <summary>More than the longest of the tables of a few numbers: a longer one is no such table, and is read this far.</summary>
    private const int MaxHeaderLength = 1024;

    /// <summary>The identifiers of the names <c>H</c> and <c>x</c> in CFF, which every CFF font shares.</summary>
    private const int CapitalH = 41;
    private const int SmallX = 89;

    private readonly PdfFileSource _source;
    private readonly PdfDiagnostics _diagnostics;
    private readonly PdfLimitGuard _guard;

    /// <summary>How much of the source is read: <see cref="PdfReaderLimits.MaxFontLength"/> at most.</summary>
    private readonly long _length;

    private readonly FontTableRecord[] _tables;
    private readonly int _metricCount;
    private readonly bool _isBold;
    private readonly bool _isItalic;
    private readonly (int Ascender, int Descender, int LineGap) _line;
    private bool _isDirectoryCut;
    private bool _limitReported;
    private bool _checksumReported;

    private ReadOnlyMemory<byte>? _metrics;
    private int?[]? _charstringAdvances;
    private ReadOnlyMemory<byte>? _cmap;
    private FontCharacterMap? _characters;
    private FontVariationMap? _variations;
    private bool _isMacRoman;
    private bool _isSymbolic;
    private bool _isMapped;

    private FontOutlines? _outlines;
    private CharstringInterpreter? _charstrings;
    private bool _areOutlinesLoaded;
    private bool _charstringReported;
    private bool _operationsReported;
    private bool _overlapReported;
    private bool _subsetLengthReported;
    private bool _subsetWorkReported;

    /// <summary>The tables whose end was reported, a bit each: only those the library knows are listed, fewer than 64.</summary>
    private ulong _cutTables;

    private PdfFontProgram(PdfFileSource source, PdfLimitGuard guard, PdfDiagnostics diagnostics, long offset)
    {
        _source = source;
        _guard = guard;
        _diagnostics = diagnostics;
        _length = Math.Min(source.Length, guard.Bound(PdfLimit.FontLength));

        if (source.Length > _length)
        {
            ReachLength();
        }

        if (offset + 12 > _length && offset + 12 <= source.Length)
        {
            throw guard.Refusal(PdfLimit.FontLength, $"The face does not start within the first {PdfLimitGuard.FormatLength(guard.Bound(PdfLimit.FontLength))} of its source.");
        }

        var header = Read(offset, 12).Span;
        Version = header.UInt32At(0);

        if (offset == 0 && CffFont.IsCff(header))
        {
            // PDF embeds a CFF font as it is, without the tables an OpenType font has around it.
            Version = FontTag.Cff;
            _tables = [new FontTableRecord(FontTag.Cff, 0, 0, (uint)Math.Min(source.Length, uint.MaxValue))];

            if (Outlines is not CffFont cff)
            {
                throw _length < source.Length
                    ? guard.Refusal(PdfLimit.FontLength, $"No glyph of the font lies within the first {PdfLimitGuard.FormatLength(guard.Bound(PdfLimit.FontLength))} of its source.")
                    : new PdfFontFormatException("The source starts as a CFF font does, and holds none whose glyphs can be read.");
            }

            (UnitsPerEm, GlyphCount, BoundingBox) = (cff.UnitsPerEm, cff.GlyphCount, cff.BoundingBox);
            return;
        }

        if (Version is not (FontTag.TrueType or FontTag.TrueType2 or FontTag.AppleTrueType or FontTag.Type1 or FontTag.OpenType))
        {
            throw new PdfFontFormatException($"The source holds no TrueType or OpenType font: it starts with 0x{Version.ToString("X8", CultureInfo.InvariantCulture)}.");
        }

        _tables = ReadDirectory(offset, header.UInt16At(4));

        var head = LoadTable(FontTag.Head, MaxHeaderLength, least: 54).Span;
        var unitsPerEm = head.UInt16At(18);
        UnitsPerEm = unitsPerEm > 0 ? unitsPerEm : DefaultUnitsPerEm;
        BoundingBox = new PdfRectangle(head.Int16At(36), head.Int16At(38), head.Int16At(40), head.Int16At(42));
        _isBold = (head.UInt16At(44) & 1) != 0;
        _isItalic = (head.UInt16At(44) & 2) != 0;
        HasLongOffsets = head.Int16At(50) != 0;

        if (unitsPerEm == 0 && !head.IsEmpty)
        {
            WarnOf(head.Length >= 20, PdfDiagnosticCode.FontProgramTableTruncated, $"The font's head table gives no units per em; {DefaultUnitsPerEm} are taken.");
        }

        var hhea = LoadTable(FontTag.Hhea, MaxHeaderLength, least: 36).Span;
        _line = (hhea.Int16At(4), hhea.Int16At(6), hhea.Int16At(8));
        _metricCount = hhea.UInt16At(34);

        var maxp = LoadTable(FontTag.Maxp, MaxHeaderLength, least: 6).Span;
        GlyphCount = maxp.IsEmpty ? CountGlyphs() : maxp.UInt16At(4);

        ReportOutlines();
    }

    /// <summary>Gets the font's first four bytes, which say what its outlines are.</summary>
    public uint Version { get; }

    /// <summary>Gets how many units the size the face is set at holds.</summary>
    public int UnitsPerEm { get; }

    /// <summary>Gets how many glyphs the font says it holds; where it does not, how many its other tables have room for.</summary>
    public int GlyphCount { get; }

    /// <summary>Gets whether <c>loca</c> gives offsets of 32 bits, rather than halves of offsets on 16.</summary>
    public bool HasLongOffsets { get; }

    /// <summary>Gets the font's table directory, each tag once.</summary>
    public ReadOnlySpan<FontTableRecord> Tables => _tables;

    /// <summary>Gets the box the font states around all its glyphs, in units of the face.</summary>
    public PdfRectangle BoundingBox { get; }

    /// <summary>Gets the font's outlines, read on first use; null for a font without any, or whose cannot be read.</summary>
    public FontOutlines? Outlines
    {
        get
        {
            LoadOutlines();
            return _outlines;
        }
    }

    /// <summary>Gets whether the font has outlines the library draws; that it has none was reported when it was opened.</summary>
    // An empty glyf is a font of blank glyphs where loca places them all; a font of bitmaps alone may have one too.
    public bool HasOutlines =>
        HasTable(FontTag.Cff) || (IndexOf(FontTag.Glyf) is var glyf and >= 0 && (_tables[glyf].Length > 0 || PlacesEveryGlyph()));

    /// <summary>
    /// Gets whether the guard left unread some of what every glyph is found, placed and measured by: the font's directory, <c>head</c>,
    /// <c>hhea</c>, <c>maxp</c>, <c>hmtx</c>, or the <c>loca</c> of TrueType outlines; or all of its outlines, down to its first glyph's. Whatever
    /// text is drawn with such a font is lost or misplaced. Or some of <c>OS/2</c>, which says whether the font may be embedded.
    /// </summary>
    public bool IsCutByGuard =>
        _isDirectoryCut
        || (HasOutlines && (IsCut(FontTag.Head, MaxHeaderLength) || IsCut(FontTag.Hhea, MaxHeaderLength) || IsCut(FontTag.Maxp, MaxHeaderLength)
            || IsCut(FontTag.Hmtx, MaxMetricsLength) || IsCut(FontTag.Os2, MaxHeaderLength)
            || (HasTable(FontTag.Glyf)
                ? IsCut(FontTag.Loca, MaxLocationsLength) || IsCut(FontTag.Glyf, GlyfComponentReader.HeaderLength)

                // Every glyph of a CFF font has a charstring, and what a font says of itself comes before them all.
                : IsCut(FontTag.Cff, int.MaxValue) && (Outlines is not CffFont cff || cff.CharStrings[0].IsEmpty))));

    /// <summary>
    /// Gets what reading the font has cost so far, in bytes: those read of the source, one read twice counted twice, and, for what a few
    /// bytes can ask for much of — runs of characters, the codes gone through, a byte each, names, the operators of a charstring —, what each takes at most.
    /// </summary>
    public long Cost { get; private set; }

    /// <summary>Gets whether the source can still be read to its end: a file may be cut, or its share gone, while a document holds it.</summary>
    public bool IsSourceWhole => IsWhole(_source);

    /// <summary>
    /// Gets whether the font maps its characters as a font of symbols does, in a subtable of its own codes: what it draws for an ordinary
    /// character is a sign of its choice.
    /// </summary>
    public bool IsSymbolic
    {
        get
        {
            LoadCharacters();
            return _isSymbolic;
        }
    }

    /// <summary>Gives how many faces <paramref name="source"/> holds: those a collection lists, as far as the source goes, and one otherwise.</summary>
    public static int CountFaces(PdfFileSource source)
    {
        Span<byte> buffer = stackalloc byte[12];
        var header = ReadUpTo(source, 0, buffer);
        return header.UInt32At(0) == FontTag.Collection ? (int)Math.Min(header.UInt32At(8), Math.Clamp((source.Length - 12) / 4, 0, int.MaxValue)) : 1;
    }

    /// <summary>Opens the face at <paramref name="face"/>, from 0, of <paramref name="source"/>, which stays the caller's and open while the program is used.</summary>
    /// <param name="source">The font's bytes.</param>
    /// <param name="guard">The guards the font is read under.</param>
    /// <param name="diagnostics">Where what is wrong with the font is reported, then and as it is used.</param>
    /// <param name="face">Which face of a collection; 0 for a font alone.</param>
    /// <exception cref="PdfFontFormatException">The source holds no font the library reads, or no such face.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// The source is longer than <see cref="PdfReaderLimits.MaxFontLength"/>, and the guards throw or the face's first twelve bytes are not within it.
    /// </exception>
    public static PdfFontProgram Open(PdfFileSource source, PdfLimitGuard guard, PdfDiagnostics diagnostics, int face = 0)
    {
        if ((uint)face >= (uint)CountFaces(source))
        {
            throw new PdfFontFormatException(string.Create(CultureInfo.InvariantCulture, $"The source holds no face {face}."));
        }

        Span<byte> buffer = stackalloc byte[4];
        var offset = ReadUpTo(source, 0, buffer).UInt32At(0) == FontTag.Collection ? ReadUpTo(source, 12 + (4L * face), buffer).UInt32At(0) : 0;
        return new PdfFontProgram(source, guard, diagnostics, offset);
    }

    /// <summary>Tells whether the directory lists a table, whatever the font holds of it.</summary>
    public bool HasTable(uint tag) => IndexOf(tag) >= 0;

    /// <summary>
    /// Gives the advance of <paramref name="glyph"/>, in units of the face, as <c>hmtx</c> has it, or, in a CFF font alone, its charstring;
    /// 0 for a glyph the font lacks.
    /// </summary>
    public int AdvanceOf(int glyph)
    {
        if (Version == FontTag.Cff && Outlines is CffFont cff)
        {
            if ((uint)glyph >= (uint)GlyphCount)
            {
                return 0;
            }

            // A text shows a glyph many times over: its charstring runs once.
            _charstringAdvances ??= new int?[GlyphCount];
            return _charstringAdvances[glyph] ??= (int)Math.Clamp(Math.Round(RunCharstring(cff, glyph).Width), int.MinValue, int.MaxValue);
        }

        var metrics = (_metrics ??= LoadMetrics()).Span;

        // Glyphs past those the table gives an advance have the last one's: a monospaced font gives one for all.
        return (uint)glyph < (uint)GlyphCount && _metricCount > 0 ? metrics.UInt16At(4L * Math.Min(glyph, _metricCount - 1)) : 0;
    }

    /// <summary>Gives where the outline of <paramref name="glyph"/> starts after its origin, as <c>hmtx</c> has it; 0 where it does not.</summary>
    public int BearingOf(int glyph)
    {
        var metrics = (_metrics ??= LoadMetrics()).Span;

        // The table gives an advance and a bearing for the first glyphs, then a bearing alone for each of the others.
        return metrics.Int16At(glyph < _metricCount ? (4L * glyph) + 2 : (4L * _metricCount) + (2L * (glyph - _metricCount)));
    }

    /// <summary>Gives a table as the font has it, to be written in another; empty for one it lacks.</summary>
    /// <param name="tag">The table's tag.</param>
    /// <param name="most">The most read of it.</param>
    public ReadOnlyMemory<byte> CopyOf(uint tag, int most = int.MaxValue) => LoadTable(tag, most);

    /// <summary>Gives the glyph <paramref name="codePoint"/> is drawn with; 0, <c>.notdef</c>, where the font has none.</summary>
    public int GlyphOf(int codePoint)
    {
        LoadCharacters();
        var code = _isMacRoman ? MacRoman.CodeOf(codePoint) : codePoint;
        var glyph = _characters?.GlyphOf(code) ?? 0;

        // A font of symbols has the codes of one byte at U+F000 above, where Windows and FreeType look them up too.
        if (glyph == 0 && IsSymbolic && code is >= 0 and <= byte.MaxValue)
        {
            glyph = _characters!.GlyphOf(SymbolCodes + code);
        }

        return glyph < GlyphCount ? glyph : 0;
    }

    /// <summary>
    /// Gives the glyph <paramref name="codePoint"/> is drawn with before <paramref name="selector"/>, a variation selector; 0 where the
    /// font does not know the pair.
    /// </summary>
    public int GlyphOf(int codePoint, int selector)
    {
        LoadCharacters();

        if (_variations is null || !_variations.TryFind(codePoint, selector, out var glyph))
        {
            return 0;
        }

        return glyph == 0 ? GlyphOf(codePoint) : glyph < GlyphCount ? glyph : 0;
    }

    /// <summary>
    /// Reads the subtable of <c>cmap</c> its directory lists at <paramref name="index"/>, whatever its encoding; null past the last, for
    /// a format of another kind, or for one the library does not read.
    /// </summary>
    public FontCharacterMap? ReadCharacterMap(int index, out int platform, out int encoding, out int format)
    {
        var cmap = _cmap ??= LoadCharacterMaps();
        var record = 4 + (8L * index);
        var isListed = index < cmap.Span.UInt16At(2) && cmap.Span.Holds(record, 8);
        var offset = cmap.Span.UInt32At(record + 4);
        (platform, encoding, format) = isListed ? (cmap.Span.UInt16At(record), cmap.Span.UInt16At(record + 2), cmap.Span.UInt16At(offset)) : (-1, -1, -1);
        return isListed ? FontCharacterMap.Read(cmap, offset) : null;
    }

    /// <summary>
    /// Gives the smallest rectangle around the outline of <paramref name="glyph"/>, in units of the face: as its data states it, or as its
    /// charstring draws it; null for one without outline, or whose outline cannot be read.
    /// </summary>
    public PdfRectangle? BoxOf(int glyph) => BoxOf(glyph, out _);

    /// <inheritdoc cref="BoxOf(int)"/>
    /// <param name="glyph">The glyph.</param>
    /// <param name="operations">How many operators were run to find it: none where the font's data states it.</param>
    public PdfRectangle? BoxOf(int glyph, out int operations)
    {
        operations = 0;

        if ((uint)glyph >= (uint)GlyphCount)
        {
            return null;
        }

        if (Outlines is CffFont cff)
        {
            var drawn = RunCharstring(cff, glyph);
            operations = _charstrings!.Operations;

            return drawn.Box;
        }

        var data = Outlines is GlyfTable glyphs ? glyphs.HeaderOf(glyph).Span : default;

        // Data without a contour is as good as none: some fonts give a space some.
        return data.Int16At(0) == 0 ? null : new PdfRectangle(data.Int16At(2), data.Int16At(4), data.Int16At(6), data.Int16At(8));
    }

    /// <summary>
    /// Runs the charstring of <paramref name="glyph"/>, under
    /// <see cref="PdfReaderLimits.MaxCharstringOperations"/>, and reports the first that has a fault.
    /// </summary>
    /// <param name="font">The font's <see cref="Outlines"/>.</param>
    /// <param name="glyph">One of the font's glyphs.</param>
    /// <param name="use">Where the subroutines it calls are marked; null to mark none.</param>
    /// <param name="path">Where what it draws is written again; null to write nothing.</param>
    public CharstringResult RunCharstring(CffFont font, int glyph, CffSubroutineUse? use = null, CharstringWriter? path = null)
    {
        var bound = _guard.Bound(PdfLimit.CharstringOperations);
        var result = (_charstrings ??= new CharstringInterpreter(font, bound)).Run(glyph, use, path);

        // An operator reads as many operands as a charstring's stack holds, at most.
        Cost += CharstringInterpreter.MaxOperands * (long)_charstrings.Operations;

        // Where the caller asked for an exception, each such glyph throws it: none is taken as empty in silence.
        if (result.Fault == CharstringFault.Limit && (_guard.ThrowsOnLimit || !_operationsReported))
        {
            _operationsReported = true;
            _guard.Reach(
                PdfLimit.CharstringOperations,
                _diagnostics,
                string.Create(CultureInfo.InvariantCulture, $"The charstring of glyph {glyph} of a font executes more than {bound} operators; it is not run further, nor is any other such one."),
                -1);
        }
        else if (result.Fault is not (CharstringFault.None or CharstringFault.Limit or CharstringFault.Unfinished) && !_charstringReported)
        {
            _charstringReported = true;
            var problem = result.Fault switch
            {
                CharstringFault.Operands => "has an operator without the operands it takes, or too many",
                CharstringFault.Truncated => "ends within an operator or a number",
                CharstringFault.Subroutine => "calls a subroutine the font lacks, or too many within one another",
                _ => "composes it of glyphs the font lacks, or that are composed themselves",
            };
            WarnUnlessCut(PdfDiagnosticCode.FontProgramGlyphMalformed, string.Create(
                CultureInfo.InvariantCulture, $"The charstring of glyph {glyph} of the font {problem}; it is not run further. No other such glyph is reported."));
        }

        return result;
    }

    /// <summary>
    /// Gets how many bytes the glyphs of one subset may run in all: the font's length, and a kilobyte for each operator
    /// <see cref="PdfReaderLimits.MaxCharstringOperations"/> lets one glyph execute, 64 MB by default.
    /// </summary>
    public long SubsetWorkOf(CffFont font) => font.Length + (1024L * _guard.Bound(PdfLimit.CharstringOperations));

    /// <summary>
    /// Gets how many bytes a subset may write besides those it copies once: <see cref="PdfReaderLimits.MaxFontLength"/>, and a gigabyte at most:
    /// with the copies of a font of as much, all an array holds.
    /// </summary>
    public int SubsetRoom => Math.Min(_guard.Bound(PdfLimit.FontLength), 1 << 30);

    /// <summary>Reports that a subset would write more than <see cref="SubsetRoom"/>.</summary>
    public void ReachSubsetRoom()
    {
        if (_guard.ThrowsOnLimit || !_subsetLengthReported)
        {
            _subsetLengthReported = true;
            _guard.Reach(
                PdfLimit.FontLength,
                _diagnostics,
                $"A subset of the font writes more than {PdfLimitGuard.FormatLength(SubsetRoom)} of glyphs composed of others, or repeated for other texts; the others are drawn empty.",
                -1);
        }
    }

    /// <summary>Reports that the glyphs of a subset run more than <see cref="SubsetWorkOf"/>, and that one composed of two others is lost with it.</summary>
    public void ReachSubsetWork()
    {
        if (_guard.ThrowsOnLimit || !_subsetWorkReported)
        {
            _subsetWorkReported = true;
            _guard.Reach(
                PdfLimit.CharstringOperations,
                _diagnostics,
                "The charstrings of a subset of the font, and the subroutines they call, take more to run together than a kilobyte an operator; those composed of others that come after are drawn empty.",
                -1);
        }
    }

    /// <summary>Reports, once, that a subset has no room for the charstrings and the subroutines of the font: they share their bytes.</summary>
    public void ReportOverlap()
    {
        if (!_overlapReported)
        {
            _overlapReported = true;
            Warn(
                PdfDiagnosticCode.FontProgramGlyphMalformed,
                "The font's charstrings and subroutines share their bytes: what its subset has no room for is left out of it, or drawn empty.");
        }
    }

    /// <summary>Reads what the face states of itself, its names, its style and its coverage: a value that holds nothing of the program.</summary>
    public PdfFontFace ReadFace()
    {
        if (Version == FontTag.Cff && Outlines is CffFont cff)
        {
            return ReadCffFace(cff);
        }

        var os2 = LoadTable(FontTag.Os2, MaxHeaderLength).Span;
        var post = LoadTable(FontTag.Post, MaxHeaderLength).Span;
        var nameTable = LoadTable(FontTag.Name, MaxNamesLength).Span;
        var names = FontNames.Read(nameTable);
        Cost += names.Families.Sum(family => NameCost + (2 * family.Value.Length)) + names.Styles.Sum(style => NameCost + (2 * style.Length));

        if (names.IsTruncated && !nameTable.IsEmpty)
        {
            WarnUnlessCut(
                PdfDiagnosticCode.FontProgramTableTruncated,
                "The font's name table ends before the names it lists do, or gives more text than the names of a font are; those before are read.");
        }

        var width = os2.UInt16At(6);
        var selection = os2.UInt16At(62);
        var line = LineOf(os2, selection);
        var hasHeights = os2.UInt16At(0) >= 2;

        return new PdfFontFace(
            WeightOf(os2.UInt16At(4), selection),
            WidthOf(width),
            PermissionsOf(os2.UInt16At(8)),
            ReadCoverage())
        {
            Family = names.Families.Count > 0 ? names.Families[0] : null,
            FamilyNames = names.Families,
            StyleName = names.Styles.Count > 0 ? names.Styles[0] : null,
            StyleNames = names.Styles,
            PostScriptName = names.PostScriptName,
            Slope = (selection & 0x200) != 0 ? PdfFontSlope.Oblique
                : (selection & 1) != 0 || _isItalic ? PdfFontSlope.Italic
                : PdfFontSlope.Upright,
            UnitsPerEm = UnitsPerEm,
            GlyphCount = GlyphCount,
            Ascender = line.Ascender,
            Descender = line.Descender,
            LineGap = line.LineGap,
            XHeight = hasHeights && os2.Int16At(86) > 0 ? os2.Int16At(86) : HeightOf('x'),
            CapHeight = hasHeights && os2.Int16At(88) > 0 ? os2.Int16At(88) : HeightOf('H'),
            Underline = LineOf(post.Int16At(8), post.Int16At(10)),
            Strikeout = LineOf(os2.Int16At(28), os2.Int16At(26)),
            ItalicAngle = (int)post.UInt32At(4) / 65536.0,
            IsMonospaced = post.UInt32At(12) != 0,
            BoundingBox = BoundingBox,
            IsSymbolic = IsSymbolic,
        };
    }

    /// <summary>Gives a line of the text: none where the font gives it no thickness, as one without the table that states it does.</summary>
    private static PdfFontLine? LineOf(int position, int thickness) => thickness > 0 ? new PdfFontLine(position, thickness) : null;

    /// <summary>Reads what a CFF font alone states: it has no style nor lines, and names its glyphs rather than its characters.</summary>
    private PdfFontFace ReadCffFace(CffFont cff) =>
        new(PdfFontWeight.Regular, PdfFontWidth.Normal, new PdfFontPermissions(PdfFontEmbedding.Installable, AllowsSubsetting: true, AllowsOutlines: true), new PdfFontCoverage([]))
        {
            PostScriptName = cff.Name,
            Slope = cff.ItalicAngle != 0 ? PdfFontSlope.Italic : PdfFontSlope.Upright,
            UnitsPerEm = UnitsPerEm,
            GlyphCount = GlyphCount,

            // CFF places the middle of an underline, and post its top.
            Underline = LineOf(cff.UnderlinePosition + (cff.UnderlineThickness / 2), cff.UnderlineThickness),
            ItalicAngle = cff.ItalicAngle,
            IsMonospaced = cff.IsMonospaced,
            BoundingBox = BoundingBox,
            XHeight = HeightOfName(cff, SmallX),
            CapHeight = HeightOfName(cff, CapitalH),
        };

    /// <summary>Reads the characters the font has a glyph for.</summary>
    public PdfFontCoverage ReadCoverage()
    {
        LoadCharacters();

        if (_characters is null)
        {
            return new PdfFontCoverage([]);
        }

        var mapped = _characters.MappedTo(GlyphCount);
        Cost += _characters.Codes + (RunCost * mapped.Count);
        var ranges = new List<PdfCodePointRange>(mapped);

        // The encoding's codes, in the order of the characters they stand for: a font of symbols has those of one byte beside its own.
        if (_isMacRoman)
        {
            ranges.Clear();

            foreach (var range in mapped)
            {
                for (var code = range.First; code <= Math.Min(range.Last, byte.MaxValue); code++)
                {
                    var character = MacRoman.CharacterOf((byte)code);
                    ranges.Add(new PdfCodePointRange(character, character));
                }
            }
        }
        else if (_isSymbolic)
        {
            foreach (var range in mapped)
            {
                var (first, last) = (Math.Max(range.First, SymbolCodes), Math.Min(range.Last, SymbolCodes + byte.MaxValue));

                if (first <= last)
                {
                    ranges.Add(new PdfCodePointRange(first - SymbolCodes, last - SymbolCodes));
                }
            }
        }
        else
        {
            return new PdfFontCoverage([.. mapped]);
        }

        ranges.Sort((left, right) => left.First.CompareTo(right.First));
        var apart = new List<PdfCodePointRange>(ranges.Count);

        foreach (var range in ranges)
        {
            if (apart.Count == 0 || apart[^1].Last < range.First - 1)
            {
                apart.Add(range);
            }
            else if (range.Last > apart[^1].Last)
            {
                apart[^1] = apart[^1] with { Last = range.Last };
            }
        }

        return new PdfFontCoverage([.. apart]);
    }

    /// <summary>
    /// Reads the table of <paramref name="tag"/> whole, or as far as <paramref name="most"/> bytes, the source's end or the guard lets it:
    /// a view of the source's memory where it is held in memory. Empty for a table the font lacks.
    /// </summary>
    /// <param name="tag">The table.</param>
    /// <param name="most">The most bytes read.</param>
    /// <param name="least">How many bytes a sound one holds, whose absence is reported; 0 for a table a font may lack.</param>
    internal ReadOnlyMemory<byte> LoadTable(uint tag, int most = int.MaxValue, int least = 0)
    {
        var index = IndexOf(tag);

        if (index < 0)
        {
            if (least > 0)
            {
                WarnUnlessCut(PdfDiagnosticCode.FontProgramTableMissing, $"The font has no {FontTag.TextOf(tag)} table.");
            }

            return default;
        }

        var record = _tables[index];
        var wanted = (int)Math.Min(record.Length, most);
        var table = Read(record.Offset, wanted);

        if (table.Length < wanted)
        {
            // What the guard left unread is the guard's, not the font's.
            if (_length < _source.Length && record.Offset + (long)record.Length <= _source.Length)
            {
                ReachLength();
            }
            else if ((_cutTables & (1UL << index)) == 0)
            {
                _cutTables |= 1UL << index;
                Warn(PdfDiagnosticCode.FontProgramTableTruncated, string.Create(
                    CultureInfo.InvariantCulture,
                    $"The font's {FontTag.TextOf(tag)} table, {record.Length} bytes at {record.Offset}, runs past the font's end; the {table.Length} bytes there are read."));
            }
        }
        else if (wanted < least)
        {
            Warn(PdfDiagnosticCode.FontProgramTableTruncated, string.Create(
                CultureInfo.InvariantCulture, $"The font's {FontTag.TextOf(tag)} table holds {wanted} bytes of the {least} it needs; the numbers it lacks read as 0."));
        }
        else if (!_checksumReported && wanted == record.Length && SumOf(tag, table.Span) != record.CheckSum)
        {
            // Once a font: a producer that writes one table's checksum wrong writes most of them so.
            _checksumReported = true;
            _diagnostics.Record(
                PdfDiagnosticSeverity.Information,
                PdfDiagnosticCode.FontProgramChecksumMismatch,
                $"The font's {FontTag.TextOf(tag)} table does not have the checksum the font gives it; it is read as it is, and so is any other.");
        }

        return table;
    }

    /// <summary>Sums the 32-bit words of <paramref name="table"/>, zeros after its last byte, the adjustment <c>head</c> holds left out.</summary>
    internal static uint SumOf(uint tag, ReadOnlySpan<byte> table)
    {
        var sum = 0u;

        for (var at = 0; at < table.Length; at += 4)
        {
            if (tag != FontTag.Head || at != 8)
            {
                sum += at + 4 <= table.Length ? table.UInt32At(at) : LastWord(table[at..]);
            }
        }

        return sum;

        static uint LastWord(ReadOnlySpan<byte> rest)
        {
            Span<byte> word = stackalloc byte[4];
            word.Clear();
            rest.CopyTo(word);
            return ((ReadOnlySpan<byte>)word).UInt32At(0);
        }
    }

    /// <summary>
    /// Gives the weight <c>OS/2</c> states, but for a face that states the regular one and says twice, there and in <c>head</c>, that it is
    /// bold: some bold faces of Noto do (#1254).
    /// </summary>
    private PdfFontWeight WeightOf(int stated, int selection)
    {
        const int Bold = 0x20;
        return !PdfFontWeight.TryCreate(stated, out var weight) || (weight == PdfFontWeight.Regular && (selection & Bold) != 0)
            ? _isBold ? PdfFontWeight.Bold : PdfFontWeight.Regular
            : weight;
    }

    private static PdfFontWidth WidthOf(int value) => value switch
    {
        1 => PdfFontWidth.UltraCondensed,
        2 => PdfFontWidth.ExtraCondensed,
        3 => PdfFontWidth.Condensed,
        4 => PdfFontWidth.SemiCondensed,
        6 => PdfFontWidth.SemiExpanded,
        7 => PdfFontWidth.Expanded,
        8 => PdfFontWidth.ExtraExpanded,
        9 => PdfFontWidth.UltraExpanded,
        _ => PdfFontWidth.Normal,
    };

    /// <summary>Reads <c>fsType</c>: where an old font sets several of the bits of its license, the least restrictive holds, as OpenType says.</summary>
    private static PdfFontPermissions PermissionsOf(int type) => new(
        (type & 0x8) != 0 ? PdfFontEmbedding.Editable
            : (type & 0x4) != 0 ? PdfFontEmbedding.PreviewAndPrint
            : (type & 0x2) != 0 ? PdfFontEmbedding.Restricted
            : PdfFontEmbedding.Installable,
        AllowsSubsetting: (type & 0x100) == 0,
        AllowsOutlines: (type & 0x200) == 0);

    /// <summary>
    /// Gives a line's ascent, descent and gap: <c>hhea</c>'s, or the typographic ones of <c>OS/2</c> where the font asks for them; where the one
    /// asked for is all zeros, the next that is not.
    /// </summary>
    private (int Ascender, int Descender, int LineGap) LineOf(ReadOnlySpan<byte> os2, int selection)
    {
        const int UseTypographicMetrics = 0x80;
        var typographic = (os2.Int16At(68), os2.Int16At(70), os2.Int16At(72));

        if ((selection & UseTypographicMetrics) != 0 && typographic is not (0, 0, _))
        {
            return typographic;
        }

        return _line is not (0, 0, _) ? _line
            : typographic is not (0, 0, _) ? typographic
            : (os2.UInt16At(74), -os2.UInt16At(76), 0);
    }

    /// <summary>Measures a flat letter, for a font that does not state how high such letters are; null where it has no outline for it.</summary>
    private int? HeightOf(char letter) => HeightOf(GlyphOf(letter));

    private int? HeightOf(int glyph) => glyph > 0 && BoxOf(glyph) is { Top: > 0 and <= int.MaxValue } box ? (int)Math.Round(box.Top) : null;

    // A CFF font alone names its glyphs, unless it is keyed by CIDs, which say nothing of what a glyph shows.
    private int? HeightOfName(CffFont cff, int name) => cff.IsKeyedByCid ? null : HeightOf(cff.GlyphOf(name));

    /// <summary>Tells whether the guard, rather than the font's end, left unread some of the <paramref name="most"/> bytes read of a table.</summary>
    private bool IsCut(uint tag, int most) =>
        IndexOf(tag) is var index and >= 0 && _tables[index] is var record
        && record.Offset < _source.Length && Math.Min(record.Offset + Math.Min(record.Length, most), _source.Length) > _length;

    private int IndexOf(uint tag)
    {
        for (var i = 0; i < _tables.Length; i++)
        {
            if (_tables[i].Tag == tag)
            {
                return i;
            }
        }

        return -1;
    }

    private FontTableRecord[] ReadDirectory(long offset, int count)
    {
        const int Record = 16;
        var directory = Read(offset + 12, count * Record).Span;
        var tables = new List<FontTableRecord>();

        if (directory.Length < count * Record)
        {
            _isDirectoryCut = _length < _source.Length;
            WarnUnlessCut(PdfDiagnosticCode.FontProgramTableTruncated, string.Create(
                CultureInfo.InvariantCulture, $"The font lists {count} tables, and ends after {directory.Length / Record} of them."));
        }

        for (var at = 0; at + Record <= directory.Length; at += Record)
        {
            var record = new FontTableRecord(directory.UInt32At(at), directory.UInt32At(at + 4), directory.UInt32At(at + 8), directory.UInt32At(at + 12));

            // Only the tables the library reads, or hands to what shapes a text, are kept, the first of a tag. An empty one is as good as none, but for glyf: a font whose
            // glyphs are all blank has it so.
            if ((record.Length > 0 || record.Tag == FontTag.Glyf) && IsKnown(record.Tag) && !tables.Exists(table => table.Tag == record.Tag))
            {
                tables.Add(record);
            }
        }

        return [.. tables];
    }

    /// <summary>Tells whether the library reads, or tells the presence of, a table: what bounds the directory it keeps, whatever a font lists.</summary>
    private static bool IsKnown(uint tag) => tag is FontTag.Cff or FontTag.Cff2 or FontTag.Cmap or FontTag.Cvt or FontTag.Fpgm or FontTag.Fvar or FontTag.Gdef or FontTag.Glyf or FontTag.Gpos
        or FontTag.Gsub or FontTag.Head or FontTag.Hhea or FontTag.Hmtx or FontTag.Kern or FontTag.Loca or FontTag.Maxp or FontTag.Name or FontTag.Os2 or FontTag.Post or FontTag.Prep;

    /// <summary>Says which of the font's outlines the library does not draw as the font has them.</summary>
    private void ReportOutlines()
    {
        if (HasTable(FontTag.Fvar))
        {
            Warn(PdfDiagnosticCode.FontProgramUnsupported, "The font is variable; it is used at its default instance.");
        }

        if (HasOutlines)
        {
            return;
        }

        WarnUnlessCut(PdfDiagnosticCode.FontProgramUnsupported, HasTable(FontTag.Cff2)
            ? "The font's outlines are in a CFF2 table, which the library does not read."
            : "The font has no outlines, in a glyf or a CFF table: bitmaps at most, which the library does not read.");
    }

    private bool PlacesEveryGlyph() => IndexOf(FontTag.Loca) is var loca and >= 0 && _tables[loca].Length / (HasLongOffsets ? 4 : 2) > GlyphCount;

    /// <summary>Counts the glyphs of a font without <c>maxp</c>: those <c>loca</c> gives a place, or, without one, those <c>hmtx</c> has room for.</summary>
    private int CountGlyphs()
    {
        // glyf's outlines are read once the glyphs are counted, and CFF's count themselves.
        if (!HasTable(FontTag.Glyf) && Outlines is CffFont cff)
        {
            return cff.GlyphCount;
        }

        var offsets = IndexOf(FontTag.Loca);

        if (offsets >= 0)
        {
            return (int)Math.Clamp((_tables[offsets].Length / (HasLongOffsets ? 4 : 2)) - 1L, 0, ushort.MaxValue);
        }

        var metrics = IndexOf(FontTag.Hmtx);
        return metrics < 0 ? 0 : (int)Math.Min(_tables[metrics].Length / 4, ushort.MaxValue);
    }

    /// <summary>Reads the places of the font's glyphs on first use: those of <c>glyf</c>, or, for a font without it, of <c>CFF</c>.</summary>
    private void LoadOutlines()
    {
        if (_areOutlinesLoaded)
        {
            return;
        }

        // Marked once the tables are read, so that a source that fails then is read again.
        if (IndexOf(FontTag.Glyf) is var glyf and >= 0)
        {
            var locations = LoadTable(FontTag.Loca, MaxLocationsLength, least: HasLongOffsets ? 8 : 4);
            _areOutlinesLoaded = true;
            _outlines = new GlyfTable(Read, _tables[glyf], _length, isCut: _length < _source.Length, locations, HasLongOffsets, GlyphCount, _diagnostics);
            return;
        }

        var outlines = Version == FontTag.Cff ? Read(0, int.MaxValue) : HasTable(FontTag.Cff) ? LoadTable(FontTag.Cff) : default;
        _areOutlinesLoaded = true;

        if (!HasTable(FontTag.Cff))
        {
            return;
        }

        var cff = CffFont.Read(outlines);

        if (cff is null)
        {
            WarnUnlessCut(PdfDiagnosticCode.FontProgramTableTruncated, "The font's CFF outlines hold no charstring that can be read; every glyph is taken as empty.");
            return;
        }

        if (cff.CharstringType != 2)
        {
            Warn(PdfDiagnosticCode.FontProgramUnsupported, string.Create(
                CultureInfo.InvariantCulture, $"The font's CFF outlines are charstrings of type {cff.CharstringType}, which the library does not read."));
            return;
        }

        if (cff.Problem is not null)
        {
            WarnUnlessCut(PdfDiagnosticCode.FontProgramTableTruncated, $"The font's CFF outlines are damaged: {cff.Problem}.");
        }
        else if (GlyphCount > 0 && cff.GlyphCount != GlyphCount)
        {
            WarnUnlessCut(PdfDiagnosticCode.FontProgramTableTruncated, string.Create(
                CultureInfo.InvariantCulture, $"The font's maxp table counts {GlyphCount} glyphs, and its CFF outlines hold {cff.GlyphCount}; those both have are drawn."));
        }

        _outlines = cff;
    }

    private ReadOnlyMemory<byte> LoadMetrics()
    {
        var metrics = LoadTable(FontTag.Hmtx, MaxMetricsLength, least: 4);
        var needed = Math.Min(_metricCount, GlyphCount);

        if (_metricCount == 0 && HasTable(FontTag.Hhea))
        {
            WarnUnlessCut(PdfDiagnosticCode.FontProgramTableTruncated, "The font's hhea table counts no advance in hmtx; every glyph's reads as 0.");
        }
        else if (IndexOf(FontTag.Hmtx) is var index and >= 0 && _tables[index].Length is >= 4 and var held && held < 4 * needed)
        {
            Warn(PdfDiagnosticCode.FontProgramTableTruncated, string.Create(
                CultureInfo.InvariantCulture, $"The font's hmtx table holds {held / 4} of the {needed} advances its hhea table counts; the others read as 0."));
        }

        return metrics;
    }

    // A CFF font alone has no such table, and is not missed one.
    private ReadOnlyMemory<byte> LoadCharacterMaps() => LoadTable(FontTag.Cmap, least: Version == FontTag.Cff ? 0 : 4);

    /// <summary>
    /// Chooses the subtable characters are looked up in, on first use: all of Unicode for Windows, for Unicode, then its first plane,
    /// then a symbol font's own codes, then the oldest, Mac OS Roman; the first of them that is whole, unless one before it, cut short,
    /// still maps as many characters.
    /// </summary>
    private void LoadCharacters()
    {
        if (_isMapped)
        {
            return;
        }

        // Marked once the table is read, so that a source that fails then is read again.
        var cmap = _cmap ??= LoadCharacterMaps();
        _isMapped = true;
        var bytes = cmap.Span;
        var stated = bytes.UInt16At(2);
        var count = (int)Math.Min(stated, Math.Max(0L, bytes.Length - 4) / 8);

        if (stated > count)
        {
            WarnUnlessCut(PdfDiagnosticCode.FontProgramTableTruncated, string.Create(
                CultureInfo.InvariantCulture, $"The font's cmap table lists {stated} subtables, and ends after {count} of them."));
        }

        // Subtables are often listed for two encodings, and read once. Read lists where those cut short start: a whole one ends the search.
        Span<long> read = stackalloc long[RankCount];
        var (best, held, cuts, unread, isTold) = (-1, 0L, 0, -1, false);

        for (var rank = 0; rank < RankCount; rank++)
        {
            // The first subtable of an encoding alone: a font has no other, and one that lists thousands is not read thousands of times.
            var record = RecordOf(bytes, count, rank);

            if (record < 0)
            {
                continue;
            }

            var offset = bytes.UInt32At(record + 4);

            if (read[..cuts].Contains(offset))
            {
                continue;
            }

            // A subtable lies past the table's header and the record that lists it: one said to lie before is the font's fault, whatever was read of it.
            if (offset < 12 || !bytes.Holds(offset, 2))
            {
                isTold = true;
                WarnOf(offset < 12, PdfDiagnosticCode.FontProgramTableTruncated, string.Create(
                    CultureInfo.InvariantCulture, $"The font's cmap table, {bytes.Length} bytes, places a subtable at {offset}, where none can be; it is left out."));
                continue;
            }

            var format = bytes.UInt16At(offset);
            var characters = FontCharacterMap.Read(cmap, offset);

            if (characters is null)
            {
                unread = format;
                continue;
            }

            ReportCut(characters.IsTruncated || characters.IsMisstated, format);
            isTold |= characters.IsTruncated;

            // Counted only where there is a choice: a sound font's first subtable is whole.
            var isCounted = characters.IsTruncated || best >= 0;
            var mapped = isCounted ? characters.CountMapped(GlyphCount) : 0;
            Cost += isCounted ? characters.Codes : 0;

            if (mapped > best && (mapped > 0 || !characters.IsTruncated))
            {
                (_characters, _isMacRoman, _isSymbolic, best) = (characters, rank == MacRomanRank, rank == SymbolRank, mapped);
            }

            held += characters.RunsRead;
            Cost += RunCost * characters.RunsRead;

            // Past the runs a sound subtable can hold, the others are the same bytes read again.
            if (!characters.IsTruncated || held > FontCharacterMap.MaxGroups)
            {
                break;
            }

            read[cuts++] = offset;
        }

        if (_characters is null && unread >= 0)
        {
            Warn(PdfDiagnosticCode.FontProgramUnsupported, string.Create(
                CultureInfo.InvariantCulture, $"The font maps its characters in a subtable of cmap of format {unread}, which the library does not read."));
        }
        else if (_characters is null && count > 0 && !isTold)
        {
            WarnUnlessCut(PdfDiagnosticCode.FontProgramUnsupported, string.Create(
                CultureInfo.InvariantCulture,
                $"The font maps its characters in no encoding the library looks them up in: its first is {bytes.UInt16At(6)} of platform {bytes.UInt16At(4)}."));
        }

        for (var i = 0; i < count && _variations is null; i++)
        {
            var record = 4 + (8L * i);

            if (bytes.UInt16At(record) == 0 && bytes.UInt16At(record + 2) == 5 && bytes.UInt16At(bytes.UInt32At(record + 4)) == 14)
            {
                _variations = new FontVariationMap(cmap, bytes.UInt32At(record + 4));
                ReportCut(_variations.IsTruncated, 14);
            }
        }
    }

    private const int RankCount = 10;

    /// <summary>What a run of characters costs, in bytes: to read, to sort and to keep.</summary>
    private const long RunCost = 32;

    /// <summary>What a name costs beside its text, in bytes.</summary>
    private const long NameCost = 200;

    /// <summary>The rank of the one encoding looked up in otherwise than by Unicode.</summary>
    private const int MacRomanRank = RankCount - 1;

    /// <summary>The rank of a font of symbols' own codes.</summary>
    private const int SymbolRank = MacRomanRank - 1;

    /// <summary>Where a font of symbols has the codes of one byte.</summary>
    private const int SymbolCodes = 0xF000;

    /// <summary>Gives where the first subtable of a rank is listed; -1 where none is.</summary>
    private static int RecordOf(ReadOnlySpan<byte> cmap, int count, int rank)
    {
        for (var record = 4; record < 4 + (8 * count); record += 8)
        {
            if (RankOf(cmap.UInt16At(record), cmap.UInt16At(record + 2)) == rank)
            {
                return record;
            }
        }

        return -1;
    }

    /// <summary>Gives how soon a subtable is chosen, by its platform and its encoding; <see cref="RankCount"/> for one that says nothing of Unicode.</summary>
    private static int RankOf(int platform, int encoding) => (platform, encoding) switch
    {
        (3, 10) => 0,
        (0, 4) => 1,
        (0, 6) => 2,
        (3, 1) => 3,
        (0, 3) => 4,
        (0, 2) => 5,
        (0, 1) => 6,
        (0, 0) => 7,
        (3, 0) => 8,
        (1, 0) => 9,
        _ => RankCount,
    };

    private void ReportCut(bool isTruncated, int format)
    {
        if (isTruncated)
        {
            WarnUnlessCut(PdfDiagnosticCode.FontProgramTableTruncated, string.Create(
                CultureInfo.InvariantCulture, $"A subtable of format {format} runs past the end of the font's cmap table."));
        }
    }

    /// <summary>Reads <paramref name="length"/> bytes at <paramref name="offset"/>, or those there are: no more is allocated than the source holds.</summary>
    private ReadOnlyMemory<byte> Read(long offset, int length)
    {
        var held = (int)Math.Clamp(_length - offset, 0, length);

        if (held == 0)
        {
            return default;
        }

        Cost += held;

        if (_source.TryLend(offset, held, out var lent))
        {
            return lent;
        }

        var bytes = new byte[held];

        if (!TryFill(_source, offset, bytes))
        {
            throw SourceCut();
        }

        return bytes;
    }

    private static ReadOnlySpan<byte> ReadUpTo(PdfFileSource source, long offset, Span<byte> buffer)
    {
        var held = (int)Math.Clamp(source.Length - offset, 0, buffer.Length);
        return held == 0 ? default : TryFill(source, offset, buffer[..held]) ? buffer[..held] : throw SourceCut();
    }

    /// <summary>Tells whether <paramref name="source"/> still holds its last byte.</summary>
    internal static bool IsWhole(PdfFileSource source)
    {
        try
        {
            Span<byte> last = stackalloc byte[1];
            return source.Read(source.Length - 1, last) == 1;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>Reads bytes that lie within the length the source had when it was opened; false where it no longer holds them all.</summary>
    private static bool TryFill(PdfFileSource source, long offset, Span<byte> buffer) => source.Fill(offset, buffer) == buffer.Length;

    /// <summary>Gives what a file cut since it was opened is refused with: what it lacks is no damage of the font, whose glyphs would be blank.</summary>
    private static PdfFontFormatException SourceCut() => new("The font file is shorter than when it was opened: it no longer holds the font.");

    private void ReachLength()
    {
        if (!_limitReported)
        {
            _limitReported = true;
            _guard.Reach(
                PdfLimit.FontLength,
                _diagnostics,
                $"A font program runs past {PdfLimitGuard.FormatLength(_guard.Bound(PdfLimit.FontLength))}; only the tables within it are read.",
                -1);
        }
    }

    private void Warn(PdfDiagnosticCode code, string message) => _diagnostics.RecordWarning(code, message);

    /// <summary>Reports what is the font's own fault where <paramref name="isCertain"/>, and otherwise unless the guard may have caused it.</summary>
    private void WarnOf(bool isCertain, PdfDiagnosticCode code, string message)
    {
        if (isCertain)
        {
            Warn(code, message);
        }
        else
        {
            WarnUnlessCut(code, message);
        }
    }

    /// <summary>Reports what a font read to its end lacks: of one the guard cut, reported already, it may be what was not read.</summary>
    private void WarnUnlessCut(PdfDiagnosticCode code, string message)
    {
        if (_length == _source.Length)
        {
            Warn(code, message);
        }
    }
}
