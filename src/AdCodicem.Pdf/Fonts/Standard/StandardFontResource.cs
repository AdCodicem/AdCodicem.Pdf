using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Fonts.Standard;

/// <summary>A standard font as a document uses it: the codes it shows, and the objects that describe it, written when the document finishes.</summary>
/// <remarks>
/// The dictionary always gives the widths and the descriptor, which PDF 2.0 requires of these fonts as of any other (ISO 32000-2,
/// Table 109) and PDF 1.5 made the rule (ISO 32000-1, 9.6.2.2).
/// </remarks>
internal sealed class StandardFontResource(StandardFontMetrics metrics)
{
    private readonly bool[] _used = new bool[256];
    private int _first = byte.MaxValue;
    private int _last;

    /// <summary>Gets the font's metrics.</summary>
    public StandardFontMetrics Metrics { get; } = metrics;

    /// <summary>Gets or sets what names the font in the document's content; null until something is drawn with it.</summary>
    public PdfFontReference? Reference { get; set; }

    /// <summary>Gets the characters drawn as boxes for want of a glyph.</summary>
    public MissingCharacters Missing { get; } = new();

    /// <summary>Records that <paramref name="code"/> is shown.</summary>
    public void Use(byte code)
    {
        _used[code] = true;
        (_first, _last) = (Math.Min(_first, code), Math.Max(_last, code));
    }

    /// <summary>Gets a value indicating whether a code of the font is shown; false where others drew all of what asked for it.</summary>
    private bool IsUsed => _first <= _last;

    /// <summary>Writes the font and its descriptor.</summary>
    /// <param name="writer">What writes the document.</param>
    /// <param name="id">The number reserved for the font.</param>
    /// <param name="compressed">Whether streams are compressed.</param>
    /// <param name="grouped">Whether the other objects go in object streams.</param>
    public void Write(PdfWriter writer, PdfObjectId id, bool compressed, bool grouped)
    {
        // The content sets the font even where no character is its own: it is written, with the width of a space.
        var (first, last) = IsUsed ? (_first, _last) : (' ', ' ');
        var descriptor = writer.Reserve();
        var font = new PdfDictionary(8);
        font.Set(PdfName.Type, PdfName.Font);
        font.Set(PdfName.Subtype, PdfName.Get("Type1"));
        font.Set(PdfName.Get("BaseFont"), PdfName.Get(Metrics.Name));

        // A font of symbols has its own encoding, which is said by saying none, and whose glyphs' names few extractors know.
        if (Metrics.Glyphs == StandardGlyphs.Latin)
        {
            font.Set(PdfName.Get("Encoding"), PdfName.Get(Metrics.Encoding.Name));
        }
        else
        {
            var characters = writer.Reserve();
            WriteCharacters(writer, characters, compressed);
            font.Set(PdfName.Get("ToUnicode"), PdfObjectCopier.Own(characters));
        }

        font.Set(PdfName.Get("FirstChar"), PdfInteger.Create(first));
        font.Set(PdfName.Get("LastChar"), PdfInteger.Create(last));
        var widths = new PdfArray(last - first + 1);

        for (var code = first; code <= last; code++)
        {
            widths.Add(PdfInteger.Create(Metrics.WidthOf((byte)code, Metrics.Encoding)));
        }

        font.Set(PdfName.Get("Widths"), widths);
        font.Set(PdfName.Get("FontDescriptor"), PdfObjectCopier.Own(descriptor));
        writer.WriteObject(id, font, BalancedPageTree.OwnNumbers.Instance, grouped);
        writer.WriteObject(descriptor, Describe(), BalancedPageTree.OwnNumbers.Instance, grouped);
    }

    /// <summary>Reports what the document lost by the font.</summary>
    public void Report(PdfDiagnostics diagnostics, PdfGenerationOptions options)
    {
        if (IsUsed && options.Target != ConformanceTarget.None)
        {
            diagnostics.Add(
                PdfDiagnosticSeverity.ConformanceLoss,
                PdfDiagnosticCode.TextStandardFontNotEmbedded,
                $"The standard font {Metrics.Name} is not embedded, which PDF/A and PDF/UA require of every font.");
        }
        else if (IsUsed && options.Version == PdfOutputVersion.Pdf20)
        {
            diagnostics.Warn(
                PdfDiagnosticCode.TextStandardFontNotEmbedded,
                $"The standard font {Metrics.Name} is not embedded, which PDF 2.0 deprecates.");
        }

        if (Missing.Count > 0)
        {
            diagnostics.Warn(
                PdfDiagnosticCode.TextCodePointNotCovered,
                $"The font {Metrics.Name} has no glyph for {Missing}: a box is drawn in place of each.");
        }
    }

    /// <summary>Writes the CMap that says which character each code shown is (ISO 32000-1, 9.10.3).</summary>
    private void WriteCharacters(PdfWriter writer, PdfObjectId id, bool compressed)
    {
        var mappings = new List<string>();

        for (var code = _first; code <= _last; code++)
        {
            if (_used[code] && Metrics.Encoding.CharacterOf((byte)code) is { } character)
            {
                mappings.Add(string.Create(CultureInfo.InvariantCulture, $"<{code:X2}> <{(int)character:X4}>\n"));
            }
        }

        var map = new StringBuilder("""
            /CIDInit /ProcSet findresource begin
            12 dict begin
            begincmap
            /CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def
            /CMapName /Adobe-Identity-UCS def
            /CMapType 2 def
            1 begincodespacerange
            <00> <FF>
            endcodespacerange

            """.ReplaceLineEndings("\n"));

        // A block holds 100 at most.
        foreach (var block in mappings.Chunk(100))
        {
            map.Append(CultureInfo.InvariantCulture, $"{block.Length} beginbfchar\n").AppendJoin("", block).Append("endbfchar\n");
        }

        map.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
        writer.BeginStream(id, new PdfDictionary(1), compressed).Write(Encoding.ASCII.GetBytes(map.ToString()));
        writer.EndStream();
    }

    /// <summary>Gives the descriptor (ISO 32000-1, 9.8).</summary>
    private PdfDictionary Describe()
    {
        var shape = Metrics.Shape;
        var latin = Metrics.Glyphs == StandardGlyphs.Latin;
        var fixedPitch = Metrics.Name.StartsWith("Courier", StringComparison.Ordinal);
        var serif = fixedPitch || Metrics.Name.StartsWith("Times", StringComparison.Ordinal);
        var flags = (fixedPitch ? 1 : 0) | (serif ? 2 : 0) | (latin ? 32 : 4) | (shape.ItalicAngle != 0 ? 64 : 0);
        var box = new PdfArray(4);
        box.Add(PdfInteger.Create(shape.Box.Left));
        box.Add(PdfInteger.Create(shape.Box.Bottom));
        box.Add(PdfInteger.Create(shape.Box.Right));
        box.Add(PdfInteger.Create(shape.Box.Top));
        var descriptor = new PdfDictionary(11);
        descriptor.Set(PdfName.Type, PdfName.Get("FontDescriptor"));
        descriptor.Set(PdfName.Get("FontName"), PdfName.Get(Metrics.Name));
        descriptor.Set(PdfName.Get("Flags"), PdfInteger.Create(flags));
        descriptor.Set(PdfName.Get("FontBBox"), box);
        descriptor.Set(PdfName.Get("ItalicAngle"), new PdfReal(shape.ItalicAngle));
        descriptor.Set(PdfName.Get("Ascent"), PdfInteger.Create(shape.Ascender));
        descriptor.Set(PdfName.Get("Descent"), PdfInteger.Create(shape.Descender));

        if (latin)
        {
            descriptor.Set(PdfName.Get("CapHeight"), PdfInteger.Create(shape.CapHeight));
            descriptor.Set(PdfName.Get("XHeight"), PdfInteger.Create(shape.XHeight));
        }

        descriptor.Set(PdfName.Get("StemV"), PdfInteger.Create(shape.Stem));
        return descriptor;
    }
}
