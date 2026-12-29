using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Fonts.Embedding;

/// <summary>
/// A face embedded in a document (<c>docs/milestones/M08.md</c>, embedding): the codes its content shows, given as it is drawn, and the
/// objects that describe the font, written when the document finishes.
/// </summary>
/// <remarks>A code is on two bytes, and is at once the CID and the number of the glyph in the program embedded.</remarks>
internal sealed class PdfFontResource
{
    /// <summary>The most characters of a face's name written: a name has 127 bytes at most (ISO 32000-1, annex C), and a subset's tag takes seven.</summary>
    private const int MaxNameLength = 120;

    private readonly PdfFontFace _face;
    private readonly PdfFontProgram _program;
    private readonly FontSubsetter _subsetter;
    private readonly Dictionary<int, PdfRectangle?> _boxes = new(SeededComparer.Instance);

    /// <summary>Starts the resource of <paramref name="face"/>, whose <paramref name="program"/> stays open until it is written.</summary>
    /// <exception cref="PdfFontFormatException">The font has no outline the library reads: there is nothing to embed.</exception>
    public PdfFontResource(PdfFontFace face, PdfFontProgram program)
    {
        _face = face;
        _program = program;
        Name = NameOf(face);
        _subsetter = new FontSubsetter(program, isWhole: !face.Permissions.AllowsSubsetting);
    }

    /// <summary>Gets the name of the face, as the file has it but for its tag.</summary>
    public string Name { get; }

    /// <summary>Gets or sets what names the font in the document's content; null until something is drawn with it.</summary>
    public PdfFontReference? Reference { get; set; }

    /// <summary>Gives the code that shows <paramref name="glyph"/> standing for <paramref name="text"/>, <see cref="UnicodeMap.MaxLength"/> characters at most.</summary>
    /// <returns>Whether the font says that the code stands for the text; false where it has no room to, and the page has to.</returns>
    public bool TryUse(int glyph, ReadOnlySpan<char> text, out ushort code)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(text.Length, UnicodeMap.MaxLength);
        var says = _subsetter.TryAdd(glyph, text, out var number);
        code = (ushort)number;
        return says;
    }

    /// <summary>Gives a code that shows <paramref name="glyph"/> where the page says what it stands for.</summary>
    public ushort Use(int glyph) => (ushort)_subsetter.Add(glyph);

    /// <summary>
    /// Gives the advance of <paramref name="glyph"/> in thousandths of the size, rounded: the font declares it, so that what the library
    /// lays out is what a viewer advances by.
    /// </summary>
    public int WidthOf(int glyph) => Scale(_program.AdvanceOf(glyph));

    /// <summary>Gives the smallest rectangle around <paramref name="glyph"/>, in thousandths of the size; null for one without outline.</summary>
    /// <remarks>Each is asked of the font once: a text may show an accent any number of times, whose charstring has to run.</remarks>
    public PdfRectangle? BoxOf(int glyph)
    {
        if (!_boxes.TryGetValue(glyph, out var box))
        {
            var unit = 1000d / _program.UnitsPerEm;
            box = _program.BoxOf(glyph) is { } read ? new PdfRectangle(read.Left * unit, read.Bottom * unit, read.Right * unit, read.Top * unit) : null;
            _boxes.Add(glyph, box);
        }

        return box;
    }

    /// <summary>Writes the font, its descendant, its descriptor, its characters and its program.</summary>
    /// <param name="writer">What writes the document.</param>
    /// <param name="id">The number reserved for the font.</param>
    /// <param name="compressed">Whether streams are compressed.</param>
    /// <param name="grouped">Whether the other objects go in object streams.</param>
    /// <param name="listsGlyphs">Whether the descriptor lists the glyphs of the program, which PDF/A-1 asks for and PDF 2.0 deprecates.</param>
    public void Write(PdfWriter writer, PdfObjectId id, bool compressed, bool grouped, bool listsGlyphs)
    {
        var subset = _subsetter.Finish();

        // The tag says that a program is a subset (ISO 32000-1, 9.6.4), which one that holds the whole face is not.
        var name = PdfName.Get(_face.Permissions.AllowsSubsetting ? $"{subset.Tag}+{Name}" : Name);
        var (descendant, descriptor, characters, file) = (writer.Reserve(), writer.Reserve(), writer.Reserve(), writer.Reserve());
        PdfObjectId? glyphs = listsGlyphs ? writer.Reserve() : null;

        var font = new PdfDictionary(6);
        font.Set(PdfName.Type, PdfName.Font);
        font.Set(PdfName.Subtype, PdfName.Get("Type0"));
        font.Set(PdfName.Get("BaseFont"), name);
        font.Set(PdfName.Get("Encoding"), PdfName.Get("Identity-H"));
        font.Set(PdfName.Get("DescendantFonts"), ArrayOf(PdfObjectCopier.Own(descendant)));
        font.Set(PdfName.Get("ToUnicode"), PdfObjectCopier.Own(characters));
        Write(id, font);
        Write(descendant, Descend(subset, name, descriptor));
        Write(descriptor, Describe(subset, name, file, glyphs));

        var texts = new string[_subsetter.Count];

        for (var code = 0; code < texts.Length; code++)
        {
            texts[code] = _subsetter.TextOf(code);
        }

        WriteStream(characters, new PdfDictionary(2), UnicodeMap.Write(texts));
        var stream = new PdfDictionary(4);

        if (subset.IsCff)
        {
            stream.Set(PdfName.Subtype, PdfName.Get("CIDFontType0C"));
        }
        else
        {
            stream.Set(PdfName.Get("Length1"), PdfInteger.Create(subset.Program.Length));
        }

        WriteStream(file, stream, subset.Program.Span);

        if (glyphs is { } list)
        {
            WriteStream(list, new PdfDictionary(2), ListOf(subset.Glyphs.Count + subset.Blanks));
        }

        void Write(PdfObjectId number, PdfDictionary dictionary) =>
            writer.WriteObject(number, dictionary, BalancedPageTree.OwnNumbers.Instance, grouped);

        void WriteStream(PdfObjectId number, PdfDictionary dictionary, ReadOnlySpan<byte> data)
        {
            writer.BeginStream(number, dictionary, compressed).Write(data);
            writer.EndStream();
        }
    }

    /// <summary>Gives the name of <paramref name="face"/> as PostScript has it, without what no name of its own holds, nor what would be escaped.</summary>
    private static string NameOf(PdfFontFace face)
    {
        var name = string.Concat((face.PostScriptName ?? face.Family?.ToString() ?? "").Where(static c => c is > ' ' and <= '~' && !"()<>[]{}/%#".Contains(c, StringComparison.Ordinal)));
        return name.Length == 0 ? "Font" : name[..Math.Min(name.Length, MaxNameLength)];
    }

    /// <summary>Gives <c>/CIDSet</c>: a bit for each glyph of the program, the highest of a byte first.</summary>
    private static byte[] ListOf(int count)
    {
        var list = new byte[(count + 7) / 8];
        list.AsSpan().Fill(0xFF);
        list[^1] = (byte)(0xFF << ((8 * list.Length) - count));
        return list;
    }

    private static PdfArray ArrayOf(params ReadOnlySpan<PdfObject> items)
    {
        var array = new PdfArray(items.Length);

        foreach (var item in items)
        {
            array.Add(item);
        }

        return array;
    }

    /// <summary>Gives the font keyed by CIDs that the codes are those of (ISO 32000-1, 9.7.4).</summary>
    private PdfDictionary Descend(FontSubset subset, PdfName name, PdfObjectId descriptor)
    {
        var widths = new int[subset.Glyphs.Count];

        for (var cid = 0; cid < widths.Length; cid++)
        {
            widths[cid] = WidthOf(subset.Glyphs[cid]);
        }

        var system = new PdfDictionary(3);
        system.Set(PdfName.Get("Registry"), PdfString.FromText("Adobe"));
        system.Set(PdfName.Get("Ordering"), PdfString.FromText("Identity"));
        system.Set(PdfName.Get("Supplement"), PdfInteger.Create(0));
        var usual = CidWidths.MostFrequent(widths);
        var font = new PdfDictionary(8);
        font.Set(PdfName.Type, PdfName.Font);
        font.Set(PdfName.Subtype, PdfName.Get(subset.IsCff ? "CIDFontType0" : "CIDFontType2"));
        font.Set(PdfName.Get("BaseFont"), name);
        font.Set(PdfName.Get("CIDSystemInfo"), system);
        font.Set(PdfName.Get("FontDescriptor"), PdfObjectCopier.Own(descriptor));
        font.Set(PdfName.Get("DW"), PdfInteger.Create(usual));

        if (CidWidths.Write(widths, usual) is { Count: > 0 } others)
        {
            font.Set(PdfName.Get("W"), others);
        }

        if (!subset.IsCff)
        {
            font.Set(PdfName.Get("CIDToGIDMap"), PdfName.Get("Identity"));
        }

        return font;
    }

    /// <summary>Gives the descriptor (ISO 32000-1, 9.8).</summary>
    private PdfDictionary Describe(FontSubset subset, PdfName name, PdfObjectId file, PdfObjectId? glyphs)
    {
        // Its characters are not those of the standard Latin set, which is what symbolic says.
        const int Symbolic = 4;
        const int Italic = 64;
        var flags = Symbolic | (_face.IsMonospaced ? 1 : 0) | (_face.ItalicAngle != 0 || _face.Slope != PdfFontSlope.Upright ? Italic : 0);
        var box = _face.BoundingBox;
        var descriptor = new PdfDictionary(13);
        descriptor.Set(PdfName.Type, PdfName.Get("FontDescriptor"));
        descriptor.Set(PdfName.Get("FontName"), name);
        descriptor.Set(PdfName.Get("Flags"), PdfInteger.Create(flags));
        descriptor.Set(PdfName.Get("FontBBox"), ArrayOf(
            PdfInteger.Create(Scale(box.Left)), PdfInteger.Create(Scale(box.Bottom)), PdfInteger.Create(Scale(box.Right)), PdfInteger.Create(Scale(box.Top))));
        descriptor.Set(PdfName.Get("ItalicAngle"), new PdfReal(_face.ItalicAngle));
        descriptor.Set(PdfName.Get("Ascent"), PdfInteger.Create(Scale(_face.Ascender)));
        descriptor.Set(PdfName.Get("Descent"), PdfInteger.Create(Scale(_face.Descender)));
        descriptor.Set(PdfName.Get("CapHeight"), PdfInteger.Create(Scale(_face.CapHeight ?? _face.Ascender)));
        descriptor.Set(PdfName.Get("StemV"), PdfInteger.Create(StemOf(_face.Weight)));
        descriptor.Set(PdfName.Get(subset.IsCff ? "FontFile3" : "FontFile2"), PdfObjectCopier.Own(file));

        if (glyphs is { } list)
        {
            descriptor.Set(PdfName.Get("CIDSet"), PdfObjectCopier.Own(list));
        }

        return descriptor;
    }

    /// <summary>Estimates how thick the stems of a face are, which no table says: 88 for a regular one, 166 for a bold one.</summary>
    private static int StemOf(PdfFontWeight weight) => 50 + (int)Math.Round(Math.Pow(weight.Value / 65.0, 2), MidpointRounding.AwayFromZero);

    private int Scale(double value) => (int)Math.Round(value * 1000 / _program.UnitsPerEm, MidpointRounding.AwayFromZero);
}
