using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// The fonts a document draws with: those that a page, a form XObject, a tiling pattern, an annotation's appearance or a
/// Type 3 glyph reaches (<see cref="FontCensus"/>), each described and its embedded program read, one at a time.
/// </summary>
/// <remarks>
/// The interactive form's default resources are left out: no page draws with them until a field's appearance is made anew.
/// The fonts come in the order of their object numbers, then those written in a resource dictionary.
/// </remarks>
internal static class DocumentFonts
{
    private static readonly PdfName Type0 = PdfName.Get("Type0");
    private static readonly PdfName Type1 = PdfName.Get("Type1");
    private static readonly PdfName MMType1 = PdfName.Get("MMType1");
    private static readonly PdfName Type3 = PdfName.Get("Type3");
    private static readonly PdfName TrueType = PdfName.Get("TrueType");
    private static readonly PdfName CidFontType0 = PdfName.Get("CIDFontType0");
    private static readonly PdfName CidFontType2 = PdfName.Get("CIDFontType2");
    private static readonly PdfName BaseFont = PdfName.Get("BaseFont");
    private static readonly PdfName FontName = PdfName.Get("FontName");
    private static readonly PdfName FontDescriptor = PdfName.Get("FontDescriptor");
    private static readonly PdfName DescendantFonts = PdfName.Get("DescendantFonts");
    private static readonly PdfName Encoding = PdfName.Get("Encoding");

    /// <summary>What no font may name, being what a font has without a name (ISO 32000-1, Table 111), and some do.</summary>
    private static readonly PdfName StandardEncoding = PdfName.Get("StandardEncoding");

    private static readonly PdfName BaseEncoding = PdfName.Get("BaseEncoding");
    private static readonly PdfName Differences = PdfName.Get("Differences");
    private static readonly PdfName CMapName = PdfName.Get("CMapName");
    private static readonly PdfName ToUnicode = PdfName.Get("ToUnicode");
    private static readonly PdfName[] Programs = [PdfName.Get("FontFile"), PdfName.Get("FontFile2"), PdfName.Get("FontFile3")];

    /// <summary>Lists the fonts of <paramref name="document"/>.</summary>
    /// <exception cref="ArgumentException"><paramref name="document"/> is not one a <see cref="PdfReader"/> opened.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static IReadOnlyList<DocumentFont> List(IPdfDocument document, CancellationToken cancellationToken = default)
    {
        var opened = PdfDocument.Of(document);
        cancellationToken.ThrowIfCancellationRequested();
        var census = FontCensus.Run(opened, PageTreeWalk.Run(opened), formResources: false);
        var reading = new FontEntryReading(opened.Reader);
        var fonts = new List<DocumentFont>(census.Fonts.Count);

        var programs = new ProgramReading(opened.Reader.Guard);

        foreach (var entry in census.Fonts)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (reading.Read(entry, out var id) is { } font)
            {
                fonts.Add(Describe(font, id, entry.Key, programs));
            }
        }

        return fonts;
    }

    private static DocumentFont Describe(PdfDictionary font, PdfObjectId id, PdfName? key, ProgramReading programs)
    {
        var subtype = font.GetName(PdfName.Subtype);
        var composite = subtype == Type0;
        var described = composite && font.GetRaw(DescendantFonts).AsArray() is { Count: > 0 } descendants
            ? descendants.Resolved(0) as PdfDictionary ?? font
            : font;
        var descriptor = described.GetRaw(FontDescriptor).AsDictionary();
        var program = subtype == Type3 ? null : programs.Read(descriptor);

        return new DocumentFont(
            NameOf(font, BaseFont) ?? NameOf(descriptor, FontName),
            TypeOf(subtype, described, program?.Format),
            composite ? CompositeEncoding(font) : SimpleEncoding(font),
            font.Get(ToUnicode) is PdfStream,
            id,
            key,
            program);
    }

    /// <summary>Gives a name of a dictionary; null for one that is absent, empty or no name.</summary>
    private static string? NameOf(PdfDictionary? dictionary, PdfName key) => dictionary?.GetName(key)?.Value is { Length: > 0 } name ? name : null;

    private static DocumentFontType TypeOf(PdfName? subtype, PdfDictionary described, FontProgramFormat? program)
    {
        if (subtype == Type3)
        {
            return DocumentFontType.Type3;
        }

        var composite = subtype == Type0;

        return program switch
        {
            FontProgramFormat.Type1 => composite ? DocumentFontType.Unknown : DocumentFontType.Type1,
            FontProgramFormat.Cff => composite ? DocumentFontType.CidType0C : DocumentFontType.Type1C,
            FontProgramFormat.OpenTypeCff => composite ? DocumentFontType.CidType0COpenType : DocumentFontType.Type1COpenType,
            FontProgramFormat.TrueType => composite ? DocumentFontType.CidTrueType : DocumentFontType.TrueType,
            _ when composite => TypeOfDescendant(described.GetName(PdfName.Subtype)),
            _ when subtype == TrueType => DocumentFontType.TrueType,
            _ when subtype == Type1 || subtype == MMType1 => DocumentFontType.Type1,
            _ => DocumentFontType.Unknown,
        };
    }

    /// <summary>Says what a composite font is by its CIDFont's subtype: unknown where the file has no CIDFont to say it, cut before it, say.</summary>
    private static DocumentFontType TypeOfDescendant(PdfName? subtype) =>
        subtype == CidFontType2 ? DocumentFontType.CidTrueType : subtype == CidFontType0 ? DocumentFontType.CidType0 : DocumentFontType.Unknown;

    /// <summary>
    /// Names the encoding a simple font's dictionary gives, in the words of <c>pdffonts</c>: a predefined one without its
    /// <c>Encoding</c>; <c>Custom</c> for one with <c>/Differences</c>; <c>Builtin</c>, the font's own, where it gives none. <c>pdffonts</c>
    /// names there the one it takes itself, <c>WinAnsi</c> for an embedded TrueType font.
    /// </summary>
    private static string SimpleEncoding(PdfDictionary font)
    {
        var encoding = font.GetRaw(Encoding).Resolved();

        if (encoding is PdfDictionary dictionary)
        {
            if (dictionary.GetRaw(Differences).AsArray() is { Count: > 0 })
            {
                return "Custom";
            }

            encoding = dictionary.GetRaw(BaseEncoding).Resolved();
        }

        const string Suffix = "Encoding";
        return encoding is PdfName name && (Validation.FontNames.Encodings.Contains(name.Value) || name == StandardEncoding)
            ? name.Value[..^Suffix.Length]
            : "Builtin";
    }

    /// <summary>Names a composite font's CMap: a predefined one, or the name an embedded one gives itself.</summary>
    private static string CompositeEncoding(PdfDictionary font) => font.GetRaw(Encoding).Resolved() switch
    {
        PdfName name => name.Value,
        PdfStream map => map.Dictionary.GetName(CMapName)?.Value ?? "Custom",
        _ => "Unknown",
    };

    /// <summary>
    /// Opens a program and reads its table of advances, for how many glyphs it has and what is wrong with it. Its characters are not
    /// read: a font a document embeds may do without them. Nor are its outlines, which is where a CFF font alone has its advances: a glyph may
    /// take <see cref="PdfReaderLimits.MaxCharstringOperations"/>, and a file hold thousands of fonts of some hundred bytes.
    /// </summary>
    private static int? CountGlyphs(ReadOnlyMemory<byte> data, FontProgramFormat format, PdfLimitGuard guard, PdfDiagnostics diagnostics)
    {
        using var source = PdfFileSource.FromMemory(data);

        try
        {
            var program = PdfFontProgram.Open(source, guard, diagnostics);

            if (format != FontProgramFormat.Cff)
            {
                _ = program.AdvanceOf(0);
            }

            return program.GlyphCount;
        }
        catch (PdfFontFormatException)
        {
            return null;
        }
        catch (PdfLimitExceededException) when (!guard.ThrowsOnLimit)
        {
            // The face starts past the guard, which was reported when the program was opened.
            return null;
        }
    }

    private static FontProgramFormat FormatOf(ReadOnlySpan<byte> data) => data switch
    {
        [(byte)'%', (byte)'!', ..] or [0x80, 0x01, ..] => FontProgramFormat.Type1,
        [(byte)'O', (byte)'T', (byte)'T', (byte)'O', ..] => FontProgramFormat.OpenTypeCff,
        [0, 1, 0, 0, ..] or [(byte)'t', (byte)'r', (byte)'u', (byte)'e', ..] or [(byte)'t', (byte)'t', (byte)'c', (byte)'f', ..] => FontProgramFormat.TrueType,
        [1, _, >= 4, >= 1 and <= 4, ..] => FontProgramFormat.Cff,
        _ => FontProgramFormat.Unknown,
    };

    /// <summary>
    /// Reads the programs of a document's fonts, each once — fonts share one where a producer writes it for two encodings —, until
    /// what was read and decoded comes to <see cref="PdfReaderLimits.MaxContentCheckLength"/>, counted as the validator counts it: a file
    /// of some kilobytes may hold thousands that each decode to <see cref="PdfReaderLimits.MaxDecodedStreamLength"/>.
    /// </summary>
    private sealed class ProgramReading(PdfLimitGuard guard)
    {
        private readonly Dictionary<int, DocumentFontProgram> _programs = new(SeededComparer.Instance);
        private readonly ContentBudget _budget = new(guard);

        /// <summary>Reads the program <paramref name="descriptor"/> names; null where it names none.</summary>
        public DocumentFontProgram? Read(PdfDictionary? descriptor)
        {
            foreach (var key in Programs)
            {
                if (descriptor.GetRaw(key) is not PdfReference reference || reference.Resolved() is not PdfStream stream)
                {
                    continue;
                }

                if (!_programs.TryGetValue(reference.Id.Number, out var program))
                {
                    program = Read(reference.Id, stream);
                    _programs.Add(reference.Id.Number, program);
                }

                return program;
            }

            return null;
        }

        private DocumentFontProgram Read(PdfObjectId id, PdfStream stream)
        {
            var diagnostics = new PdfDiagnostics();

            if (_budget.IsSpent)
            {
                if (!_budget.Reported)
                {
                    _budget.Reported = true;
                    guard.Reach(
                        PdfLimit.ContentCheck,
                        $"The font programs read and decoded take {CountText.Bytes(_budget.Weighed)}: those of the fonts left are not read.",
                        stream.Data.Position);
                }

                return new DocumentFontProgram(id, FontProgramFormat.Unknown, null, diagnostics);
            }

            var data = PdfFilterPipeline.Decode(stream, diagnostics, out var produced);
            _budget.Spend(Math.Min(stream.Data.Length, guard.Bound(PdfLimit.StreamLength)) + produced);
            var format = FormatOf(data.Span);
            var glyphs = format is FontProgramFormat.TrueType or FontProgramFormat.OpenTypeCff or FontProgramFormat.Cff ? CountGlyphs(data, format, stream.Data.LimitGuard, diagnostics) : null;
            return new DocumentFontProgram(id, format, glyphs, diagnostics);
        }
    }
}
