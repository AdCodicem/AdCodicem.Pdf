using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Fonts;

/// <summary>Writes the glyphs a document draws of a font of CFF outlines as a CFF font keyed by CIDs, each glyph's CID its number.</summary>
/// <remarks>
/// <para>
/// A font keyed by names becomes one of a single Font DICT, which holds its Private DICT; its <c>FontMatrix</c> stays in the Top DICT. A font keyed by CIDs
/// keeps the Font DICTs its glyphs have.
/// </para>
/// <para>
/// A charstring is the source's, byte for byte, and calls subroutines by the numbers it did: one that no glyph kept calls is a
/// <c>return</c> alone. Two kinds are written anew. A glyph composed of two others by their codes in the Standard encoding, which a font
/// keyed by CIDs has not, is drawn whole, without its hints; and one whose charstring has a fault is empty, with its width.
/// </para>
/// </remarks>
internal static class CffSubsetWriter
{
    private const int CharacterSet = 15;
    private const int CharStrings = 17;
    private const int Private = 18;
    private const int Subroutines = 19;
    private const int Matrix = CffDictReader.Escape + 7;
    private const int CollectionAndOrder = CffDictReader.Escape + 30;
    private const int CharacterCount = CffDictReader.Escape + 34;
    private const int FontDicts = CffDictReader.Escape + 36;
    private const int FontDictSelect = CffDictReader.Escape + 37;
    private const int FontDictName = CffDictReader.Escape + 38;

    /// <summary>The number of the first string a font gives: those before it are the format's own.</summary>
    private const int FirstString = 391;

    /// <summary>
    /// The longest charstring written again for a second text its glyph stands for, in bytes. A longer one is a subroutine that each of its
    /// numbers calls: a font whose one glyph of many megabytes stands for every character would be written once for each.
    /// </summary>
    private const int MaxRepeatedLength = 64;

    /// <summary>What stands for a subroutine no glyph calls: <c>return</c>.</summary>
    private static readonly byte[] _blank = [11];

    /// <summary>What a glyph drawn empty for want of room is: <c>endchar</c>.</summary>
    private static readonly byte[] _end = [14];

    /// <summary>Writes the font.</summary>
    /// <param name="program">The source.</param>
    /// <param name="font">Its outlines.</param>
    /// <param name="sources">The glyph of the source each glyph is.</param>
    public static byte[] Write(PdfFontProgram program, CffFont font, List<int> sources)
    {
        var use = new CffSubroutineUse(font, program.SubsetWorkOf(font));
        var allowance = new Allowance(program, font);
        var written = new Charstring?[program.GlyphCount];

        foreach (var glyph in sources)
        {
            if (written[glyph] is { } known)
            {
                known.Uses++;
                continue;
            }

            written[glyph] = CharstringOf(program, font, glyph, use, allowance);
        }

        var name = NameOf(font);
        var dicts = sources.Select(font.FontDictOf).Distinct(SeededComparer.Instance).Order().ToList();
        var shared = Kept(font.GlobalSubroutines, use.IsGlobalUsed, allowance);
        Share(written, shared, use);
        var subroutines = Index(shared);
        var characters = Characters(sources.Count);
        var select = Select(sources, font, dicts);
        var glyphs = Index(Charstrings(sources, written, allowance));

        // An offset takes five bytes whatever it is, so that what it leads to stays where it is once all are known.
        var charactersAt = Start(0, 0, 0, 0).Length;
        var selectAt = charactersAt + characters.Length;
        var glyphsAt = selectAt + select.Length;
        var dictsAt = glyphsAt + glyphs.Length;
        var privatesAt = dictsAt + Index(dicts.ConvertAll<ReadOnlyMemory<byte>>(dict => FontDictOf(program, font, dict, 0, 0))).Length;
        var (privates, places) = Privates(font, dicts, use, allowance);
        var fontDicts = dicts.ConvertAll<ReadOnlyMemory<byte>>(dict => FontDictOf(program, font, dict, places[dict].Length, privatesAt + places[dict].Offset));

        return [.. Start(charactersAt, selectAt, glyphsAt, dictsAt), .. characters, .. select, .. glyphs, .. Index(fontDicts), .. privates];

        byte[] Start(int characterSet, int fontDictSelect, int charStrings, int fontDictArray)
        {
            var top = new ArrayBufferWriter<byte>();
            Entry(top, CollectionAndOrder, FirstString, FirstString + 1, 0);
            CopyTop(top, font, hasMatrix: !IsRescaled(program, font));

            // One matrix for all is the Top DICT's, where FreeType takes the units of the em from.
            if (IsRescaled(program, font))
            {
                Reals(top, [1.0 / program.UnitsPerEm, 0, 0, 1.0 / program.UnitsPerEm, 0, 0]);
                Operator(top, Matrix);
            }
            else if (IsMatrixShared(font))
            {
                Reals(top, font.FontDicts[0].Matrix.Span);
                Operator(top, Matrix);
            }

            Entry(top, CharacterCount, sources.Count);
            Entry(top, CharacterSet, characterSet);
            Entry(top, FontDictSelect, fontDictSelect);
            Entry(top, CharStrings, charStrings);
            Entry(top, FontDicts, fontDictArray);
            return [1, 0, 4, 4, .. Index([name]), .. Index([top.WrittenMemory]), .. Index(["Adobe"u8.ToArray(), "Identity"u8.ToArray(), name]), .. subroutines];
        }
    }

    /// <summary>Gives the font's name, without the characters a PostScript name cannot have, spaces among them.</summary>
    private static byte[] NameOf(CffFont font)
    {
        var name = Encoding.Latin1.GetBytes(font.Name ?? string.Empty);
        name = Array.FindAll(name, static character => character is > (byte)' ' and < 127 && !"[](){}<>/%"u8.Contains(character));
        return name.Length > 0 ? name : [.. "Subset"u8];
    }

    /// <summary>
    /// Tells whether the font's own scale is not the one it is measured in: that of the sfnt around it, which FreeType draws it at as well.
    /// Font DICTs of several scales keep theirs, which one for all would lose.
    /// </summary>
    private static bool IsRescaled(PdfFontProgram program, CffFont font) =>
        font.UnitsPerEm != program.UnitsPerEm && font.FontDicts.All(dict => dict.Matrix.Span.SequenceEqual(font.FontDicts[0].Matrix.Span));

    /// <summary>Tells whether the font's scale is that of its Font DICTs, the same in each, without one in its Top DICT, where FreeType would not see it.</summary>
    private static bool IsMatrixShared(CffFont font)
    {
        var matrix = font.FontDicts[0].Matrix;
        return font.Matrix.IsEmpty && !matrix.IsEmpty && matrix.Span[0] != 1 && font.FontDicts.All(dict => dict.Matrix.Span.SequenceEqual(matrix.Span));
    }

    /// <summary>Gives what a glyph kept is written as, and counts it as copied: <c>endchar</c> alone where there is no room for it.</summary>
    private static Charstring CharstringOf(PdfFontProgram program, CffFont font, int glyph, CffSubroutineUse use, Allowance allowance)
    {
        var result = program.RunCharstring(font, glyph, use);
        var isComposed = result.Base > 0;

        // One that was not run to its end for its length is valid: it is kept as it is, and every subroutine with it, those it calls not being known.
        if (!isComposed && result.Fault is (CharstringFault.None or CharstringFault.Limit or CharstringFault.Unfinished))
        {
            // One of no byte draws nothing, and the sanitizer refuses it.
            var charstring = font.CharStrings[glyph];
            var depth = result.Fault == CharstringFault.None ? result.Depth : CharstringInterpreter.MaxDepth;
            return new Charstring(charstring.Length > 0 && allowance.Take(charstring.Length) ? charstring : _end, depth);
        }

        var output = new ArrayBufferWriter<byte>();
        var writer = new CharstringWriter(output, allowance.Room);
        var dict = font.FontDicts[font.FontDictOf(glyph)];
        writer.Width(result.Width, dict.DefaultWidth, dict.NominalWidth);

        // Without a fault it is a composed one. Once one had no room, none is run for nothing.
        if (result.Fault == CharstringFault.None && !allowance.IsFull)
        {
            _ = program.RunCharstring(font, glyph, path: writer);
        }
        else if (result.Fault == CharstringFault.Unfinished)
        {
            program.ReachSubsetWork();
        }

        writer.End();
        return new Charstring(allowance.Write(output.WrittenCount) ? output.WrittenMemory : _end, 0);
    }

    /// <summary>
    /// Makes subroutines of the long glyphs that stand for several texts, the longest to repeat first: in the place of global ones no glyph
    /// calls, or after the last, as far as the number added to a call stays what the font's own calls count on. Where the font calls none, that
    /// number is what the glyphs shared make it.
    /// </summary>
    private static void Share(Charstring?[] written, List<ReadOnlyMemory<byte>> subroutines, CffSubroutineUse use)
    {
        var isKept = subroutines.Count > 0;

        // Those that had no room are called all the same: a glyph in the place of one could call itself.
        if (!isKept && use.HasGlobal)
        {
            return;
        }

        var repeated = written.OfType<Charstring>()
            .Where(charstring => charstring.Uses > 1 && charstring.Code.Length > MaxRepeatedLength && charstring.Depth < CharstringInterpreter.MaxDepth)
            .OrderByDescending(charstring => (long)charstring.Code.Length * charstring.Uses)
            .ToList();
        var (next, bias) = (0, CharstringInterpreter.BiasOf(isKept ? subroutines.Count : repeated.Count));

        foreach (var charstring in repeated)
        {
            while (next < use.GlobalCount && use.IsGlobalUsed(next))
            {
                next++;
            }

            if (next == subroutines.Count)
            {
                if (isKept && (next == ushort.MaxValue || CharstringInterpreter.BiasOf(next + 1) != bias))
                {
                    return;
                }

                subroutines.Add(_blank);
            }

            subroutines[next] = charstring.Code;
            charstring.Code = CharstringWriter.CallOf(next - bias);
            next++;
        }
    }

    /// <summary>Gives the charstring of each glyph written; one that is no subroutine, and is long, is repeated as far as there is room for it.</summary>
    private static List<ReadOnlyMemory<byte>> Charstrings(List<int> sources, Charstring?[] written, Allowance allowance)
    {
        var charstrings = new List<ReadOnlyMemory<byte>>(sources.Count);

        foreach (var glyph in sources)
        {
            var charstring = written[glyph]!;
            var isFirst = charstring.Uses >= 0;
            charstring.Uses = -1;
            charstrings.Add(isFirst || charstring.Code.Length <= MaxRepeatedLength || allowance.Write(charstring.Code.Length) ? charstring.Code : _end);
        }

        return charstrings;
    }

    /// <summary>Gives the subroutines a glyph kept calls, a blank for each other; none where none is called.</summary>
    private static List<ReadOnlyMemory<byte>> Kept(CffIndex subroutines, Func<int, bool> isUsed, Allowance allowance)
    {
        if (!Enumerable.Range(0, subroutines.Count).Any(isUsed) || !allowance.Take(subroutines.HeaderLength))
        {
            return [];
        }

        var kept = new List<ReadOnlyMemory<byte>>(subroutines.Count);

        for (var i = 0; i < subroutines.Count; i++)
        {
            kept.Add(isUsed(i) && allowance.Take(subroutines[i].Length) ? subroutines[i] : _blank);
        }

        return kept;
    }

    /// <summary>Writes the CID of each glyph, its number: a run of all but the first, whose CID is 0 whatever the font says.</summary>
    private static byte[] Characters(int count) => count > 1 ? [2, 0, 1, (byte)((count - 2) >> 8), (byte)(count - 2)] : [0];

    /// <summary>Writes which Font DICT each glyph has, in runs.</summary>
    private static byte[] Select(List<int> sources, CffFont font, List<int> dicts)
    {
        var runs = new List<byte>();
        var last = -1;

        for (var number = 0; number < sources.Count; number++)
        {
            if (font.FontDictOf(sources[number]) is var dict && dict != last)
            {
                runs.AddRange([(byte)(number >> 8), (byte)number, (byte)dicts.IndexOf(dict)]);
                last = dict;
            }
        }

        var count = runs.Count / 3;
        return [3, (byte)(count >> 8), (byte)count, .. runs, (byte)(sources.Count >> 8), (byte)sources.Count];
    }

    /// <summary>Copies what the source's Top DICT says of the face and of its outlines: its strings, which name it, are left out.</summary>
    private static void CopyTop(ArrayBufferWriter<byte> output, CffFont font, bool hasMatrix)
    {
        Span<double> operands = stackalloc double[CffDictReader.MaxOperands];
        var reader = new CffDictReader(font.Top.Span, operands);

        while (reader.Next(out var code))
        {
            // FontBBox, isFixedPitch, ItalicAngle, UnderlinePosition, UnderlineThickness, PaintType and StrokeWidth.
            if (code is 5 or (>= CffDictReader.Escape + 1 and <= CffDictReader.Escape + 5) or CffDictReader.Escape + 8 || (code == Matrix && hasMatrix))
            {
                output.Write(reader.Entry);
            }
        }
    }

    private static byte[] FontDictOf(PdfFontProgram program, CffFont font, int dict, int length, int offset)
    {
        var output = new ArrayBufferWriter<byte>();
        Entry(output, FontDictName, FirstString + 2);
        var matrix = font.FontDicts[dict].Matrix.Span;

        // A matrix of 1 without one in the Top DICT is one whose thousandth was left out: without either, a thousandth is meant.
        if (!matrix.IsEmpty && !IsRescaled(program, font) && !IsMatrixShared(font) && !(matrix[0] == 1 && font.Matrix.IsEmpty))
        {
            Reals(output, matrix);
            Operator(output, Matrix);
        }

        Entry(output, Private, length, offset);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>
    /// Writes the Private DICTs of the Font DICTs kept, then their subroutines; gives where each Font DICT's is, and its length. What
    /// several share in the source, a Private DICT or subroutines alone, they share here, with all that the glyphs of each call.
    /// </summary>
    private static (byte[] Bytes, (int Length, int Offset)[] Places) Privates(CffFont font, List<int> dicts, CffSubroutineUse use, Allowance allowance)
    {
        const int SubroutinesEntry = 6;
        var output = new ArrayBufferWriter<byte>();
        var places = new (int, int)[font.FontDicts.Count];

        // A Font DICT's number is a byte: looking for the first that shares what one has compares few of them.
        var shared = dicts.GroupBy(dict => dicts.First(other => font.FontDicts[other].Private.Equals(font.FontDicts[dict].Private)), SeededComparer.Instance)
            .Select(group => (Dicts: group.ToList(), Entries: EntriesOf(font.FontDicts[group.Key].Private.Span)))
            .ToList();
        var indexes = dicts.GroupBy(dict => dicts.First(other => font.FontDicts[other].Subroutines == font.FontDicts[dict].Subroutines), SeededComparer.Instance)
            .Select(group => (Source: font.FontDicts[group.Key].Subroutines, Kept: Kept(font.FontDicts[group.Key].Subroutines, index => group.Any(dict => use.IsLocalUsed(dict, index)), allowance)))
            .Where(item => item.Kept.Count > 0)
            .Select(item => (item.Source, Bytes: Index(item.Kept)))
            .ToList();
        var length = shared.Sum(item => item.Entries.Length + (IndexOf(item.Dicts) < 0 ? 0 : SubroutinesEntry));

        foreach (var (sharing, entries) in shared)
        {
            var at = output.WrittenCount;
            output.Write(entries);

            if (IndexOf(sharing) is var index and >= 0)
            {
                Entry(output, Subroutines, length - at + indexes.Take(index).Sum(item => item.Bytes.Length));
            }

            sharing.ForEach(dict => places[dict] = (output.WrittenCount - at, at));
        }

        indexes.ForEach(item => output.Write(item.Bytes));
        return (output.WrittenSpan.ToArray(), places);

        int IndexOf(List<int> sharing) => indexes.FindIndex(item => item.Source == font.FontDicts[sharing[0]].Subroutines);
    }

    /// <summary>Gives the entries of a Private DICT but the place of its subroutines.</summary>
    private static byte[] EntriesOf(ReadOnlySpan<byte> dict)
    {
        Span<double> operands = stackalloc double[CffDictReader.MaxOperands];
        var reader = new CffDictReader(dict, operands);
        var output = new ArrayBufferWriter<byte>();

        while (reader.Next(out var code))
        {
            // Fonts made from ones of Type 1 keep operators of theirs, ForceBoldThreshold and lenIV, that CFF has not: the sanitizer refuses them.
            if (code is (>= 6 and <= 11) or 20 or 21 or (>= CffDictReader.Escape + 9 and <= CffDictReader.Escape + 14) or CffDictReader.Escape + 17 or CffDictReader.Escape + 18)
            {
                output.Write(reader.Entry);
            }
        }

        return output.WrittenSpan.ToArray();
    }

    /// <summary>What a glyph of the source is written as.</summary>
    private sealed class Charstring(ReadOnlyMemory<byte> code, int depth)
    {
        /// <summary>Gets or sets its bytes: a call, once it is a subroutine.</summary>
        public ReadOnlyMemory<byte> Code { get; set; } = code;

        /// <summary>Gets how many calls deep its subroutines go.</summary>
        public int Depth { get; } = depth;

        /// <summary>Gets or sets how many numbers draw it; -1 once it is written.</summary>
        public int Uses { get; set; } = 1;
    }

    /// <summary>
    /// How much may still be written. The charstrings and the subroutines of a sound font lie apart, so that a copy of each is no longer than
    /// the font; one whose INDEXes give the same bytes to many would otherwise be written many times its own length.
    /// </summary>
    /// <remarks>
    /// What is written besides is under the guard on a font's length: the glyphs composed of two others, written whole, and the long ones
    /// repeated that cannot be subroutines, every one of the font's being called or theirs nested as deep as may be.
    /// </remarks>
    private sealed class Allowance(PdfFontProgram program, CffFont font)
    {
        private const int Margin = 1 << 20;
        private long _left = font.Length + Margin;

        /// <summary>Gets how many bytes may still be written besides the copies.</summary>
        public long Room { get; private set; } = program.SubsetRoom;

        /// <summary>Gets whether something had no room.</summary>
        public bool IsFull { get; private set; }

        /// <summary>Counts <paramref name="length"/> bytes as copied; false, and reported, where they are more than is left.</summary>
        public bool Take(long length)
        {
            if (length > _left)
            {
                program.ReportOverlap();
                return false;
            }

            _left -= length;
            return true;
        }

        /// <summary>Counts <paramref name="length"/> bytes as written besides the copies; false, and reported, where there is no room for them.</summary>
        public bool Write(int length)
        {
            if (length > Room)
            {
                IsFull = true;
                program.ReachSubsetRoom();
                return false;
            }

            Room -= length;
            return true;
        }
    }

    private static byte[] Index(List<ReadOnlyMemory<byte>> objects)
    {
        if (objects.Count == 0)
        {
            return [0, 0];
        }

        var length = objects.Sum(static item => (long)item.Length);
        var size = length < 0xFF ? 1 : length < 0xFFFF ? 2 : length < 0xFFFFFF ? 3 : 4;
        var index = new byte[checked((int)(3 + ((objects.Count + 1L) * size) + length))];
        BinaryPrimitives.WriteUInt16BigEndian(index, (ushort)objects.Count);
        index[2] = (byte)size;
        var (place, at) = (3, 1);

        foreach (var item in objects)
        {
            Offset(at);
            item.CopyTo(index.AsMemory(2 + ((objects.Count + 1) * size) + at));
            at += item.Length;
        }

        Offset(at);
        return index;

        void Offset(int value)
        {
            for (var i = size - 1; i >= 0; i--, value >>= 8)
            {
                index[place + i] = (byte)value;
            }

            place += size;
        }
    }

    private static void Entry(ArrayBufferWriter<byte> output, int code, params ReadOnlySpan<int> operands)
    {
        foreach (var operand in operands)
        {
            var number = output.GetSpan(5);
            number[0] = 29;
            BinaryPrimitives.WriteInt32BigEndian(number[1..], operand);
            output.Advance(5);
        }

        Operator(output, code);
    }

    private static void Operator(ArrayBufferWriter<byte> output, int code) =>
        output.Write((ReadOnlySpan<byte>)(code >= CffDictReader.Escape ? [12, (byte)code] : [(byte)code]));

    private static void Reals(ArrayBufferWriter<byte> output, ReadOnlySpan<double> values)
    {
        foreach (var value in values)
        {
            Real(output, value);
        }
    }

    /// <summary>Writes a real number, its shortest digits that read back to it on four bits each.</summary>
    private static void Real(ArrayBufferWriter<byte> output, double value)
    {
        Span<byte> digits = stackalloc byte[64];
        var count = 0;

        foreach (var character in value.ToString("R", CultureInfo.InvariantCulture).Replace("E-", "e", StringComparison.Ordinal).Replace("+", string.Empty, StringComparison.Ordinal))
        {
            digits[count++] = character switch { '.' => 10, 'E' => 11, 'e' => 12, '-' => 14, _ => (byte)(character - '0') };
        }

        digits = digits[..count];
        output.Write((ReadOnlySpan<byte>)[30]);

        for (var i = 0; i <= digits.Length; i += 2)
        {
            output.Write((ReadOnlySpan<byte>)[(byte)(((i < digits.Length ? digits[i] : 15) << 4) | (i + 1 < digits.Length ? digits[i + 1] : 15))]);
        }
    }
}
