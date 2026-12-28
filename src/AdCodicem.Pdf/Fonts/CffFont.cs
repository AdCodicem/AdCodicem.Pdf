using System.Text;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// A CFF font (Adobe TN 5176), alone as PDF embeds one or in the <c>CFF</c> table of an OpenType font: its DICTs, its character set,
/// its encoding and the places of its charstrings and subroutines, all views of the font's bytes.
/// </summary>
/// <remarks>
/// Everything in it is hostile: what cannot be read is left out and said in <see cref="Problem"/>. Only a font without a charstring
/// is none.
/// </remarks>
internal sealed class CffFont
{
    /// <summary>The most Font DICTs a font has: a glyph names its own by a byte.</summary>
    private const int MaxFontDicts = 256;

    private readonly ReadOnlyMemory<byte> _font;
    private readonly int _charset;
    private readonly int _encoding;

    /// <summary>The Font DICT of each glyph; empty where all have the first.</summary>
    private readonly byte[] _fontDictOf = [];

    /// <summary>How much of the Font DICTs and Private DICTs is still read: those of a sound font, and its Top DICT, lie apart, and hold less than it.</summary>
    private long _unread;

    private ushort[]? _characters;
    private ushort[]? _codes;

    private CffFont(ReadOnlyMemory<byte> font, string? name, CffIndex globalSubroutines, ReadOnlyMemory<byte> top)
    {
        _font = font;
        _unread = font.Length - top.Length;
        Name = name;
        GlobalSubroutines = globalSubroutines;
        Top = top;

        Span<double> operands = stackalloc double[CffDictReader.MaxOperands];
        var reader = new CffDictReader(top.Span, operands);
        var (charStrings, fontDicts, fontDictSelect) = (0, 0, 0);
        var (privateLength, privateOffset) = (0, 0);
        var matrix = Array.Empty<double>();

        while (reader.Next(out var code))
        {
            switch (code)
            {
                case 5 when reader.Operands.Length >= 4:
                    BoundingBox = new PdfRectangle(operands[0], operands[1], operands[2], operands[3]);
                    break;
                case 15:
                    _charset = reader.IntegerAt(0);
                    break;
                case 16:
                    _encoding = reader.IntegerAt(0);
                    break;
                case 17:
                    charStrings = reader.IntegerAt(0);
                    break;
                case 18:
                    (privateLength, privateOffset) = (reader.IntegerAt(0), reader.IntegerAt(1));
                    break;
                case CffDictReader.Escape + 1:
                    IsMonospaced = reader.IntegerAt(0) != 0;
                    break;
                case CffDictReader.Escape + 2 when reader.Operands.Length > 0:
                    ItalicAngle = operands[0];
                    break;
                case CffDictReader.Escape + 3:
                    UnderlinePosition = reader.IntegerAt(0);
                    break;
                case CffDictReader.Escape + 4:
                    UnderlineThickness = reader.IntegerAt(0);
                    break;
                case CffDictReader.Escape + 6:
                    CharstringType = reader.IntegerAt(0, 2);
                    break;
                case CffDictReader.Escape + 7 when reader.Operands.Length >= 6:
                    matrix = operands[..6].ToArray();
                    break;
                case CffDictReader.Escape + 30:
                    IsKeyedByCid = true;
                    break;
                case CffDictReader.Escape + 36:
                    fontDicts = reader.IntegerAt(0);
                    break;
                case CffDictReader.Escape + 37:
                    fontDictSelect = reader.IntegerAt(0);
                    break;
            }
        }

        Matrix = matrix;
        CharStrings = charStrings > 0 ? CffIndex.Read(font, charStrings) : default;

        if (CharStrings.IsTruncated)
        {
            Note("its charstrings run past its end, or do not follow one another");
        }

        if (_charset > 2 && !HoldsCharset())
        {
            Note("it does not say which character each glyph is");
        }

        if (_encoding > 1 && !font.Span.Holds(_encoding, 2))
        {
            Note("its encoding is past its end");
        }

        FontDicts = IsKeyedByCid && fontDicts > 0 ? ReadFontDicts(fontDicts) : [];

        if (FontDicts.Count == 0)
        {
            if (IsKeyedByCid)
            {
                Note("it is keyed by CIDs, and has no Font DICT");
            }

            FontDicts = [ReadPrivate([], privateOffset, privateLength, default)];
        }
        else if (FontDicts.Count > 1 || fontDictSelect > 0)
        {
            _fontDictOf = ReadFontDictSelect(fontDictSelect);
        }
    }

    /// <summary>Gets the font's PostScript name; null where it has none.</summary>
    public string? Name { get; }

    /// <summary>Gets whether the glyphs are keyed by CIDs, rather than by names.</summary>
    public bool IsKeyedByCid { get; }

    /// <summary>Gets what the font's charstrings are written in: 2, as every font in use, or 1.</summary>
    public int CharstringType { get; } = 2;

    /// <summary>Gets how many bytes the font has.</summary>
    public int Length => _font.Length;

    /// <summary>Gets the font's Top DICT.</summary>
    public ReadOnlyMemory<byte> Top { get; }

    /// <summary>Gets the font's own <c>FontMatrix</c>, six numbers; empty where it has none, a thousandth being meant.</summary>
    public ReadOnlyMemory<double> Matrix { get; }

    /// <summary>Gets the smallest rectangle that holds every glyph, as the font states it.</summary>
    public PdfRectangle BoundingBox { get; }

    /// <summary>Gets the angle the font leans at, in degrees counterclockwise.</summary>
    public double ItalicAngle { get; }

    /// <summary>Gets whether the font says that its glyphs all have one width.</summary>
    public bool IsMonospaced { get; }

    /// <summary>Gets where the middle of an underline goes.</summary>
    public int UnderlinePosition { get; } = -100;

    /// <summary>Gets how thick an underline is.</summary>
    public int UnderlineThickness { get; } = 50;

    /// <summary>Gets the glyphs' charstrings.</summary>
    public CffIndex CharStrings { get; }

    /// <summary>Gets the subroutines every glyph may call.</summary>
    public CffIndex GlobalSubroutines { get; }

    /// <summary>Gets the font's Font DICTs: at least one.</summary>
    public IReadOnlyList<CffFontDict> FontDicts { get; }

    /// <summary>Gets the first thing found wrong with the font, to end a sentence that names it; null where nothing was.</summary>
    public string? Problem { get; private set; }

    /// <summary>Gets how many glyphs the font holds.</summary>
    public int GlyphCount => CharStrings.Count;

    /// <summary>Gets how many units the size the font is set at holds, as its matrix has it.</summary>
    public int UnitsPerEm
    {
        get
        {
            // A font keyed by CIDs may leave the scale to its Font DICTs, or share it with them. A tool that leaves out a matrix of a
            // thousandth, the one meant without any, leaves the Font DICTs' one alone.
            var own = Matrix.Length > 0 ? Matrix.Span[0] : FontDicts[0].Matrix is { Length: > 0 } inner && inner.Span[0] != 1 ? 1 : 0.001;
            var scale = own * (FontDicts[0].Matrix.Length > 0 ? FontDicts[0].Matrix.Span[0] : 1);
            var units = Math.Round(1 / Math.Abs(scale));
            return units is >= 1 and <= int.MaxValue ? (int)units : 1000;
        }
    }

    /// <summary>Reads the first font of <paramref name="font"/>, a CFF font set, which PDF and OpenType alike give one font; null where it holds no charstring.</summary>
    public static CffFont? Read(ReadOnlyMemory<byte> font)
    {
        if (!IsCff(font.Span))
        {
            return null;
        }

        var names = CffIndex.Read(font, font.Span[2]);
        var tops = CffIndex.Read(font, names.End);
        var strings = CffIndex.Read(font, tops.End);
        var name = names[0];
        var read = new CffFont(font, name.IsEmpty ? null : Encoding.Latin1.GetString(name.Span[..Math.Min(name.Length, 127)]), CffIndex.Read(font, strings.End), tops[0]);
        return read.GlyphCount > 0 ? read : null;
    }

    /// <summary>Tells whether <paramref name="start"/> starts as a CFF font does: version 1, a header of 4 bytes or more, and an offset size, which nothing uses, of 4 at most.</summary>
    public static bool IsCff(ReadOnlySpan<byte> start) => start is [1, _, >= 4, <= 4, ..];

    /// <summary>Gives the Font DICT of <paramref name="glyph"/>, a position in <see cref="FontDicts"/>.</summary>
    public int FontDictOf(int glyph) => (uint)glyph < (uint)_fontDictOf.Length ? _fontDictOf[glyph] : 0;

    /// <summary>Gives the CID of <paramref name="glyph"/>, or, in a font keyed by names, the identifier of its name; 0 for one without.</summary>
    public int CharacterOf(int glyph) => (_characters ??= ReadCharacters()) is var characters && (uint)glyph < (uint)characters.Length ? characters[glyph] : 0;

    /// <summary>Gives the first glyph of a CID, or of a name's identifier; 0 where there is none.</summary>
    public int GlyphOf(int character) =>
        character is > 0 and <= ushort.MaxValue ? Math.Max(0, (_characters ??= ReadCharacters()).IndexOf((ushort)character)) : 0;

    /// <summary>Gives the glyph <paramref name="code"/> shows in the font's own encoding; 0 where it shows none, as every code of a font keyed by CIDs.</summary>
    public int GlyphOfCode(byte code) => IsKeyedByCid ? 0 : (_codes ??= ReadCodes())[code];

    private void Note(string problem) => Problem ??= problem;

    private List<CffFontDict> ReadFontDicts(int offset)
    {
        var index = CffIndex.Read(_font, offset);
        var dicts = new List<CffFontDict>(Math.Min(index.Count, MaxFontDicts));
        Span<double> operands = stackalloc double[CffDictReader.MaxOperands];

        if (index.IsTruncated)
        {
            Note("its Font DICTs run past its end");
        }

        for (var i = 0; i < Math.Min(index.Count, MaxFontDicts); i++)
        {
            var reader = new CffDictReader(IsUnread(index[i].Length) ? index[i].Span : default, operands);
            var (length, start) = (0, 0);
            var matrix = Array.Empty<double>();

            while (reader.Next(out var code))
            {
                if (code == 18)
                {
                    (length, start) = (reader.IntegerAt(0), reader.IntegerAt(1));
                }
                else if (code == CffDictReader.Escape + 7 && reader.Operands.Length >= 6)
                {
                    matrix = operands[..6].ToArray();
                }
            }

            dicts.Add(ReadPrivate(dicts, start, length, matrix));
        }

        return dicts;
    }

    /// <summary>Counts <paramref name="length"/> bytes of a DICT as read; false where they are more than the font has, which only DICTs that overlap come to.</summary>
    private bool IsUnread(int length)
    {
        if ((_unread -= length) >= 0)
        {
            return true;
        }

        Note("its Font DICTs or Private DICTs overlap; those past its length are not read");
        return false;
    }

    /// <summary>Tells whether the font holds the start of its character set, in a format there is, and what numbers each of its glyphs.</summary>
    private bool HoldsCharset()
    {
        var bytes = _font.Span;

        if (!bytes.Holds(_charset, 1) || bytes[_charset] > 2)
        {
            return false;
        }

        if (bytes[_charset] == 0)
        {
            return bytes.Holds(_charset + 1L, 2 * Math.Max(0, GlyphCount - 1));
        }

        // Runs: the first number of each, and how many follow it on one byte or two.
        var length = 2 + bytes[_charset];
        var at = _charset + 1L;

        for (var glyph = 1; glyph < GlyphCount; at += length)
        {
            if (!bytes.Holds(at, length))
            {
                return false;
            }

            glyph += 1 + (length == 3 ? bytes[(int)at + 2] : bytes.UInt16At(at + 2));
        }

        return true;
    }

    /// <summary>Reads a Private DICT, once for the Font DICTs that share it: <paramref name="read"/> are those read before.</summary>
    private CffFontDict ReadPrivate(List<CffFontDict> read, int offset, int length, ReadOnlyMemory<double> matrix)
    {
        if (length <= 0 || offset <= 0 || offset > _font.Length - length)
        {
            if (length > 0)
            {
                Note("a Private DICT runs past its end");
            }

            return new CffFontDict(0, 0, default, default, matrix);
        }

        var dict = _font.Slice(offset, length);

        foreach (var other in read)
        {
            if (other.Private.Equals(dict))
            {
                return other with { Matrix = matrix };
            }
        }

        if (!IsUnread(length))
        {
            return new CffFontDict(0, 0, default, default, matrix);
        }

        Span<double> operands = stackalloc double[CffDictReader.MaxOperands];
        var reader = new CffDictReader(dict.Span, operands);
        var (usual, nominal, subroutines) = (0.0, 0.0, 0);

        while (reader.Next(out var code))
        {
            switch (code)
            {
                case 19:
                    subroutines = reader.IntegerAt(0);
                    break;
                case 20 when reader.Operands.Length > 0:
                    usual = operands[0];
                    break;
                case 21 when reader.Operands.Length > 0:
                    nominal = operands[0];
                    break;
            }
        }

        // The subroutines' place counts from the DICT's.
        var index = subroutines > 0 ? ReadSubroutines(read, (long)offset + subroutines) : default;

        if (index.IsTruncated)
        {
            Note("its subroutines run past its end, or do not follow one another");
        }

        return new CffFontDict(usual, nominal, index, dict, matrix);
    }

    /// <summary>
    /// Reads the subroutines at <paramref name="offset"/>, once for the Private DICTs that share them: 256 may name one INDEX of 65,535
    /// objects, whose places are all looked at as it is read.
    /// </summary>
    private CffIndex ReadSubroutines(List<CffFontDict> read, long offset)
    {
        foreach (var other in read)
        {
            if (other.Subroutines.StartsAt(offset))
            {
                return other.Subroutines;
            }
        }

        return CffIndex.Read(_font, offset);
    }

    /// <summary>Reads which Font DICT each glyph has: a byte each, or runs that follow one another.</summary>
    private byte[] ReadFontDictSelect(int offset)
    {
        var bytes = _font.Span;
        var dicts = new byte[GlyphCount];
        var read = 0;
        var isSound = true;

        if (offset > 0 && bytes.Holds(offset, 1) && bytes[offset] == 0)
        {
            read = Math.Min(GlyphCount, bytes.Length - offset - 1);
            bytes.Slice(offset + 1, read).CopyTo(dicts);
        }
        else if (offset > 0 && bytes.Holds(offset, 1) && bytes[offset] == 3)
        {
            var count = bytes.UInt16At(offset + 1);

            for (var i = 0; i < count && bytes.Holds(offset + 3 + (3L * i), 5) && read < GlyphCount; i++)
            {
                var at = offset + 3 + (3L * i);
                var end = Math.Min(bytes.UInt16At(at + 3), GlyphCount);

                var first = bytes.UInt16At(at);
                isSound &= first == read && end > read;

                // A run ends where the next one starts: one that goes back takes no glyph from those before, and what follows it is read.
                if (end > Math.Max(first, read))
                {
                    read = Math.Max(first, read);
                    dicts.AsSpan(read, end - read).Fill(bytes[(int)at + 2]);
                    read = end;
                }
            }
        }

        if (read < GlyphCount || !isSound)
        {
            Note("it does not say well which Font DICT each glyph has; the first is taken for those it leaves out");
        }

        for (var glyph = 0; glyph < dicts.Length; glyph++)
        {
            if (dicts[glyph] >= FontDicts.Count)
            {
                Note("a glyph has a Font DICT the font lacks; the first is taken");
                dicts[glyph] = 0;
            }
        }

        return dicts;
    }

    /// <summary>Reads the character of each glyph: a predefined set, a number each, or runs of numbers.</summary>
    private ushort[] ReadCharacters()
    {
        var bytes = _font.Span;
        var characters = new ushort[GlyphCount];

        if (_charset is >= 0 and <= 2)
        {
            if (!IsKeyedByCid)
            {
                CffCharacterSets.Fill(_charset, characters);
                return characters;
            }

            // The predefined sets are names: a font keyed by CIDs that gives none has its glyphs' own numbers.
            for (var glyph = 0; glyph < characters.Length; glyph++)
            {
                characters[glyph] = (ushort)glyph;
            }

            return characters;
        }

        var format = bytes.Holds(_charset, 1) ? bytes[_charset] : byte.MaxValue;
        var at = _charset + 1L;

        if (format == 0)
        {
            for (var glyph = 1; glyph < characters.Length; glyph++)
            {
                characters[glyph] = (ushort)bytes.UInt16At(at + (2L * (glyph - 1)));
            }

            return characters;
        }

        var record = format switch { 1 => 3, 2 => 4, _ => int.MaxValue };

        for (var glyph = 1; glyph < characters.Length && bytes.Holds(at, record); at += record)
        {
            var first = bytes.UInt16At(at);
            var left = format == 1 ? bytes[(int)at + 2] : bytes.UInt16At(at + 2);

            for (var i = 0; i <= left && glyph < characters.Length; i++)
            {
                characters[glyph++] = (ushort)(first + i);
            }
        }

        return characters;
    }

    /// <summary>Reads the glyph of each code: of a predefined encoding, or one the font lists by its glyphs, then by names.</summary>
    private ushort[] ReadCodes()
    {
        var bytes = _font.Span;
        var codes = new ushort[256];

        if (_encoding is 0 or 1)
        {
            for (var code = 0; code < codes.Length; code++)
            {
                codes[code] = (ushort)GlyphOf(CffCharacterSets.IdentifierOf(code, _encoding == 1));
            }

            return codes;
        }

        if (!bytes.Holds(_encoding, 2))
        {
            return codes;
        }

        var (format, count, at) = (bytes[_encoding], bytes[_encoding + 1], _encoding + 2);
        var glyph = 1;

        if ((format & 0x7F) == 0)
        {
            for (; glyph <= count && glyph < GlyphCount && at < bytes.Length; glyph++)
            {
                codes[bytes[at++]] = (ushort)glyph;
            }
        }
        else if ((format & 0x7F) == 1)
        {
            for (var i = 0; i < count && bytes.Holds(at, 2); i++, at += 2)
            {
                for (var code = (int)bytes[at]; code <= bytes[at] + bytes[at + 1] && glyph < GlyphCount; code++, glyph++)
                {
                    codes[(byte)code] = (ushort)glyph;
                }
            }
        }

        if ((format & 0x80) != 0 && bytes.Holds(at, 1))
        {
            var supplements = bytes[at++];

            for (var i = 0; i < supplements && bytes.Holds(at, 3); i++, at += 3)
            {
                codes[bytes[at]] = (ushort)GlyphOf(bytes.UInt16At(at + 1));
            }
        }

        return codes;
    }
}
