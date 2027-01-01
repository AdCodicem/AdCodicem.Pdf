using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Embedding;
using AdCodicem.Pdf.Fonts.Registry;
using AdCodicem.Pdf.Fonts.Standard;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What texts are laid and drawn through, on a new document's pages as on an existing one's: the fonts drawn with, each one object
/// whatever draws with it, numbered when it is first named and written last, and what they report.
/// </summary>
/// <param name="options">How what is drawn is written.</param>
/// <param name="programs">What opens the faces drawn with; null where there are the standard fonts alone.</param>
internal abstract class DrawingHost(PdfGenerationOptions options, IFontProgramSource? programs)
{
    private readonly PdfGenerationOptions _options = options;
    private readonly IFontProgramSource? _programs = programs;
    private readonly Dictionary<PdfStandardFont, StandardFontResource> _fonts = [];
    private readonly List<EmbeddedFace> _faces = [];
    private readonly bool[] _unshaped = new bool[UnicodeScript.Count];
    private readonly PdfDiagnostics _diagnostics = new();
    private StandardText _standardText = new();
    private FaceText _faceText = new();

    /// <summary>Gets how its runs of glyphs are drawn.</summary>
    public GlyphRunText Glyphs { get; private set; } = new();

    /// <summary>Gets a value indicating whether a character no font has is refused rather than drawn as a box.</summary>
    public bool RefusesMissingCharacters => _options.MissingCharacters == PdfMissingCharacterPolicy.Refuse;

    /// <summary>Refuses a call that comes once nothing more is drawn.</summary>
    public abstract void ThrowIfOver();

    /// <summary>Has every later call refused: something was left half drawn.</summary>
    public abstract void Fail();

    /// <summary>Reserves a number, and gives what names the object written under it.</summary>
    protected abstract PdfReference Give();

    /// <summary>Starts to lay a text; one is laid at a time, since it is drawn in the call that lays it.</summary>
    /// <exception cref="InvalidOperationException">The style asks for a family, and no font is registered.</exception>
    public SimpleText TextOf(ReadOnlyMemory<char> text, PdfTextStyle style)
    {
        return style.Font switch
        {
            PdfStandardTextFont font => InStandardFont(font.Font),
            PdfFamilyTextFont font => InFaces(font),
        };

        StandardText InStandardFont(PdfStandardFont font)
        {
            _standardText.Begin(text, FontOf(font), _programs as PdfFontRegistry, style);
            return _standardText;
        }

        FaceText InFaces(PdfFamilyTextFont font)
        {
            _faceText.Begin(text, Fonts, font, style, drawsBoxes: _options.Target is not ConformanceTarget.None and not ConformanceTarget.PdfA1b);
            return _faceText;
        }
    }

    /// <summary>Gives how wide <paramref name="text"/> is on one line, laying it for that alone.</summary>
    /// <exception cref="InvalidOperationException">The style asks for a family, and no font is registered.</exception>
    public double WidthOf(string text, PdfTextStyle style)
    {
        var layout = TextOf(text.AsMemory(), style);
        layout.AddLine();
        return layout.LineWidth(0);
    }

    /// <summary>
    /// Has the document fail where the file of a face it draws with can no longer be read to its end. A font refused for another reason, or
    /// before the document draws with it, leaves the document as it was.
    /// </summary>
    public void FailWhereAFontIsLost()
    {
        if (_faces.Exists(static face => face.IsLost))
        {
            Fail();
        }
    }

    /// <summary>Records that a text of <paramref name="script"/> was drawn as it is written, without what shapes it.</summary>
    public void ReportUnshaped(int script) => _unshaped[script] = true;

    /// <summary>Gets the fonts drawn with, beside the standard ones.</summary>
    /// <exception cref="InvalidOperationException">There are the standard ones alone.</exception>
    public PdfFontRegistry Fonts => _programs as PdfFontRegistry
        ?? throw new InvalidOperationException("The document was given no fonts to draw a family with.");

    private StandardFontResource FontOf(PdfStandardFont standard)
    {
        if (!_fonts.TryGetValue(standard, out var resource))
        {
            _fonts.Add(standard, resource = new StandardFontResource(StandardFontMetrics.Find(standard.Value)!));
        }

        return resource;
    }

    /// <summary>Gives <paramref name="face"/> as the document draws with it, its fonts written when the document finishes.</summary>
    /// <exception cref="ArgumentException">The face is not one of the registry's.</exception>
    /// <exception cref="PdfFontFormatException">The face has no outline the library reads.</exception>
    public EmbeddedFace FaceOf(PdfFontFace face)
    {
        ThrowIfOver();

        // A document draws with few faces, and each is one object of the registry's.
        foreach (var known in _faces)
        {
            if (ReferenceEquals(known.Face, face))
            {
                return known;
            }
        }

        if (_programs is null)
        {
            throw new ArgumentException("The face is not one of the fonts the document was given.", nameof(face));
        }

        var opened = _programs.Open(face);

        try
        {
            var embedded = new EmbeddedFace(face, opened);
            _faces.Add(embedded);
            return embedded;
        }
        catch
        {
            opened.Dispose();
            throw;
        }
    }

    /// <summary>Gives what names <paramref name="font"/> in a page's content, its number reserved the first time it is drawn with.</summary>
    public PdfFontReference ReferenceTo(PdfFontResource font) => font.Reference ??= new PdfFontReference(Give());

    /// <summary>Gives what names <paramref name="font"/> in a page's content, its number reserved the first time it is drawn with.</summary>
    public PdfFontReference ReferenceTo(StandardFontResource font) => font.Reference ??= new PdfFontReference(Give());

    /// <summary>Writes the fonts drawn with, and reports what they lacked; nothing is drawn after.</summary>
    /// <param name="writer">What writes the document.</param>
    /// <param name="grouped">Whether the objects that are no stream go in object streams.</param>
    protected void WriteFonts(PdfWriter writer, bool grouped)
    {
        foreach (var font in _fonts.Values)
        {
            if (font.Reference is { } reference)
            {
                font.Write(writer, reference.Reference.Id, _options.Compress, grouped);
                font.Report(_diagnostics, _options);
            }
        }

        foreach (var face in _faces)
        {
            WriteFace(writer, face, grouped);
        }

        for (var script = 0; script < _unshaped.Length; script++)
        {
            if (_unshaped[script])
            {
                _diagnostics.Warn(
                    PdfDiagnosticCode.TextShapingRequired,
                    $"The document has text of the script {UnicodeScript.CodeOf(script)}, drawn a glyph a character in the order it is written, which does not write it right: DrawGlyphs draws glyphs already shaped.");
            }
        }
    }

    /// <summary>Gives what the fonts and the texts drawn reported.</summary>
    protected IEnumerable<PdfOperationDiagnostic> Reports => _diagnostics.Select(static diagnostic => new PdfOperationDiagnostic(diagnostic));

    /// <summary>Gets how many reports were counted without being kept.</summary>
    protected int SuppressedReports => _diagnostics.SuppressedCount;

    /// <summary>Adds what the fonts and the texts drawn reported to <paramref name="diagnostics"/>.</summary>
    protected void ReportTo(PdfDiagnostics diagnostics)
    {
        foreach (var diagnostic in _diagnostics)
        {
            diagnostics.Add(diagnostic.Severity, diagnostic.Code, diagnostic.Message);
        }
    }

    /// <summary>Closes the fonts, and lets go of the last text.</summary>
    protected void ReleaseFonts()
    {
        foreach (var face in _faces)
        {
            face.Dispose();
        }

        _faces.Clear();
        (_standardText, _faceText, Glyphs) = (new StandardText(), new FaceText(), new GlyphRunText());
    }

    private void WriteFace(PdfWriter writer, EmbeddedFace face, bool grouped)
    {
        if (face.Font.Reference is { } reference)
        {
            face.Font.Write(writer, reference.Reference.Id, _options.Compress, grouped, listsGlyphs: _options.Target == ConformanceTarget.PdfA1b);
        }

        var name = NameOf(face.Face);

        if (face.Font.Reference is not null && FontLoader.ForbidsEmbedding(face.Face))
        {
            Inform(
                PdfDiagnosticCode.FontProgramEmbeddingRestricted,
                $"The license of the font {name}, as the font states it, forbids embedding it; it is embedded, as the options of its registry ask.");
        }

        foreach (var report in face.Reports)
        {
            report.ReportOf(name, _diagnostics);
        }

        if (face.Missing.Count > 0)
        {
            _diagnostics.Warn(
                PdfDiagnosticCode.TextCodePointNotCovered,
                $"The font {name} has no glyph for {face.Missing}: a box, or the glyph the font has for one, is drawn in place of each.");
        }

        if (face.Fallback.Count > 0)
        {
            Inform(PdfDiagnosticCode.TextFallbackUsed, $"The font {name} draws {face.Fallback}, which no font the style asks for has.");
        }

        if (face.Imitations.HasFlag(GlyphImitations.Bold))
        {
            Inform(PdfDiagnosticCode.TextStyleSynthesized, $"The font {name} is drawn bolder than it is, for a style that asks for a bold it is not.");
        }

        if (face.Imitations.HasFlag(GlyphImitations.Oblique))
        {
            Inform(PdfDiagnosticCode.TextStyleSynthesized, $"The font {name} is drawn slanted, for a style that asks for an italic or an oblique it is not.");
        }

        if (face.Imitations.HasFlag(GlyphImitations.SmallCapitals))
        {
            Inform(PdfDiagnosticCode.TextStyleSynthesized, $"The font {name} has no small capitals: its capitals are drawn smaller, for a style that asks for some.");
        }

        if (face.Imitations.HasFlag(GlyphImitations.Position))
        {
            Inform(PdfDiagnosticCode.TextStyleSynthesized, $"The font {name} lacks a superior or an inferior character: those it has are drawn smaller and moved, for a style that asks for one.");
        }

        void Inform(PdfDiagnosticCode code, string message) => _diagnostics.Add(PdfDiagnosticSeverity.Information, code, message);
    }

    /// <summary>Gives the name a report has for a face, its start where a font makes it long.</summary>
    private static string NameOf(PdfFontFace face)
    {
        const int Most = 120;
        var name = face.PostScriptName ?? face.Family?.ToString() ?? "without a name";
        return name.Length > Most ? name[..Most] : name;
    }
}
