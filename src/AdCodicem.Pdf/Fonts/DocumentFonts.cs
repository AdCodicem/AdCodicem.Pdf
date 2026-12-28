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
    private static readonly PdfName CidFontType2 = PdfName.Get("CIDFontType2");
    private static readonly PdfName BaseFont = PdfName.Get("BaseFont");
    private static readonly PdfName FontDescriptor = PdfName.Get("FontDescriptor");
    private static readonly PdfName DescendantFonts = PdfName.Get("DescendantFonts");
    private static readonly PdfName Encoding = PdfName.Get("Encoding");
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

        // Fonts share a program where a producer writes one for two encodings: it is read once.
        var programs = new Dictionary<int, DocumentFontProgram>(SeededComparer.Instance);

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

    private static DocumentFont Describe(PdfDictionary font, PdfObjectId id, PdfName? key, Dictionary<int, DocumentFontProgram> programs)
    {
        var subtype = font.GetName(PdfName.Subtype);
        var composite = subtype == Type0;
        var described = composite && font.GetRaw(DescendantFonts).AsArray() is { Count: > 0 } descendants
            ? descendants.Resolved(0) as PdfDictionary ?? font
            : font;
        var program = subtype == Type3 ? null : ReadProgram(described.GetRaw(FontDescriptor).AsDictionary(), programs);

        return new DocumentFont(
            font.GetName(BaseFont)?.Value,
            TypeOf(subtype, described, program?.Format),
            composite ? CompositeEncoding(font) : SimpleEncoding(font),
            font.Get(ToUnicode) is PdfStream,
            id,
            key,
            program);
    }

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
            _ when composite => described.GetName(PdfName.Subtype) == CidFontType2 ? DocumentFontType.CidTrueType : DocumentFontType.CidType0,
            _ when subtype == TrueType => DocumentFontType.TrueType,
            _ when subtype == Type1 || subtype == MMType1 => DocumentFontType.Type1,
            _ => DocumentFontType.Unknown,
        };
    }

    /// <summary>
    /// Names a simple font's encoding as <c>pdffonts</c> does: a predefined one without its <c>Encoding</c>; <c>Custom</c> for one
    /// with <c>/Differences</c>; <c>Builtin</c> for the font's own.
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
        return encoding is PdfName name && Validation.FontNames.Encodings.Contains(name.Value) ? name.Value[..^Suffix.Length] : "Builtin";
    }

    /// <summary>Names a composite font's CMap: a predefined one, or the name an embedded one gives itself.</summary>
    private static string CompositeEncoding(PdfDictionary font) => font.GetRaw(Encoding).Resolved() switch
    {
        PdfName name => name.Value,
        PdfStream map => map.Dictionary.GetName(CMapName)?.Value ?? "Custom",
        _ => "Unknown",
    };

    private static DocumentFontProgram? ReadProgram(PdfDictionary? descriptor, Dictionary<int, DocumentFontProgram> programs)
    {
        foreach (var key in Programs)
        {
            if (descriptor.GetRaw(key) is not PdfReference reference || reference.Resolved() is not PdfStream stream)
            {
                continue;
            }

            if (!programs.TryGetValue(reference.Id.Number, out var program))
            {
                var diagnostics = new PdfDiagnostics();
                var data = PdfFilterPipeline.Decode(stream, diagnostics);
                var format = FormatOf(data.Span);
                var glyphs = format is FontProgramFormat.TrueType or FontProgramFormat.OpenTypeCff ? CountGlyphs(data, stream.Data.LimitGuard, diagnostics) : null;
                program = new DocumentFontProgram(reference.Id, format, glyphs, diagnostics);
                programs.Add(reference.Id.Number, program);
            }

            return program;
        }

        return null;
    }

    /// <summary>
    /// Opens a program and reads its advances, for how many glyphs it has and what is wrong with it. Its characters are not read: a
    /// font a document embeds may do without them.
    /// </summary>
    private static int? CountGlyphs(ReadOnlyMemory<byte> data, PdfLimitGuard guard, PdfDiagnostics diagnostics)
    {
        using var source = PdfFileSource.FromMemory(data);

        try
        {
            var program = PdfFontProgram.Open(source, guard, diagnostics);
            _ = program.AdvanceOf(0);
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
}
