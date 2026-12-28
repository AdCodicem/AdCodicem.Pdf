using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf fonts FILE</c>: the fonts a document draws with, in the columns of poppler's <c>pdffonts</c>, and what the library
/// makes of the program each embeds.
/// </summary>
internal sealed class FontsCommand(IDocumentOpener opener) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-fonts-1.json";

    /// <summary>The widest a name makes its column: a longer one, which a file may hold, pushes its own line alone.</summary>
    private const int MaxNameWidth = 48;

    /// <summary>The most of a name that is written: twice what a name is meant to hold at most (ISO 32000-1, Annex C).</summary>
    private const int MaxNameLength = 256;

    /// <summary>How much JSON is held before it is written out.</summary>
    private const int FlushedLength = 64 * 1024;

    /// <summary>What stands for the name of a font that has none, as <c>pdffonts</c> writes it.</summary>
    private const string NoName = "[none]";

    /// <inheritdoc/>
    public string Name => "fonts";

    /// <inheritdoc/>
    public string Summary => "List the fonts a file draws with: type, encoding, embedded, subset, mapped to Unicode.";

    /// <inheritdoc/>
    public string Synopsis => "fonts FILE";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } = [ToolOption.NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        using var document = opener.Open(arguments.Single("FILE"), allowEncrypted: false, arguments.Has(ToolOption.NoLimits.Name));
        var fonts = DocumentFonts.List(document, cancellationToken);

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson((fonts, document.Diagnostics), WriteJson);
        }
        else
        {
            WriteText(console.Out, fonts);
            console.Out.WriteDiagnosticLines(document.Diagnostics);
        }

        return ToolExitCode.Success;
    }

    private static void WriteText(TextWriter writer, IReadOnlyList<DocumentFont> fonts)
    {
        if (fonts.Count > 0)
        {
            var nameWidth = 0;
            var encodingWidth = "ENCODING".Length;

            foreach (var font in fonts)
            {
                nameWidth = Math.Max(nameWidth, NameOf(font).Length);
                encodingWidth = Math.Max(encodingWidth, Written(font.Encoding).Length);
            }

            nameWidth = Math.Min(nameWidth, MaxNameWidth);
            encodingWidth = Math.Min(encodingWidth, MaxNameWidth);
            writer.WriteLine($"{"NAME".PadRight(nameWidth)}  {"TYPE",-16}  {"ENCODING".PadRight(encodingWidth)}  EMB SUB UNI  {"OBJECT",-9}  PROGRAM");

            foreach (var font in fonts)
            {
                writer.WriteLine(
                    $"{NameOf(font).PadRight(nameWidth)}  {TypeName(font.Type),-16}  {Written(font.Encoding).PadRight(encodingWidth)}  " +
                    $"{YesNo(font.IsEmbedded),-3} {YesNo(font.IsSubset),-3} {YesNo(font.HasUnicodeMap),-3}  {ObjectOf(font),-9}  {ProgramOf(font)}");

                if (font.Program is { } program)
                {
                    writer.WriteDiagnosticLines(program.Diagnostics);
                }
            }

            writer.WriteLine();
        }

        writer.WriteLine($"{fonts.Count} {(fonts.Count == 1 ? "font" : "fonts")}, {NotEmbedded(fonts)} not embedded");
    }

    private static void WriteJson(Utf8JsonWriter writer, (IReadOnlyList<DocumentFont> Fonts, PdfDiagnostics Diagnostics) state)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteStartArray("fonts");

        foreach (var font in state.Fonts)
        {
            writer.WriteStartObject();

            if (font.Name is { } name)
            {
                writer.WriteString("name", name.Shortened(MaxNameLength));
            }

            writer.WriteString("type", TypeName(font.Type));
            writer.WriteString("encoding", font.Encoding.Shortened(MaxNameLength));
            writer.WriteBoolean("embedded", font.IsEmbedded);
            writer.WriteBoolean("subset", font.IsSubset);
            writer.WriteBoolean("toUnicode", font.HasUnicodeMap);
            writer.WriteObjectId("object", font.Object);

            if (font.Key is { } key)
            {
                writer.WriteString("key", key.Value.Shortened(MaxNameLength));
            }

            if (font.Program is { } program)
            {
                writer.WriteStartObject("program");
                writer.WriteObjectId("object", program.Object);
                writer.WriteString("format", FormatName(program.Format));

                if (program.GlyphCount is { } glyphs)
                {
                    writer.WriteNumber("glyphs", glyphs);
                }

                writer.WriteDiagnostics("diagnostics", program.Diagnostics);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();

            if (writer.BytesPending > FlushedLength)
            {
                writer.Flush();
            }
        }

        writer.WriteEndArray();
        writer.WriteNumber("notEmbedded", NotEmbedded(state.Fonts));
        writer.WriteDiagnostics("diagnostics", state.Diagnostics);
        writer.WriteEndObject();
    }

    private static int NotEmbedded(IReadOnlyList<DocumentFont> fonts)
    {
        var count = 0;

        foreach (var font in fonts)
        {
            count += font.IsEmbedded ? 0 : 1;
        }

        return count;
    }

    private static string NameOf(DocumentFont font) => font.Name is { } name ? Written(name) : NoName;

    /// <summary>A name as the table shows it: cut where it is very long, then its control characters escaped.</summary>
    private static string Written(string name) => name.Shortened(MaxNameLength).Printable();

    private static string YesNo(bool value) => value ? "yes" : "no";

    /// <summary>The font's object; for a font written in place, the object that holds it, and the name it has there.</summary>
    private static string ObjectOf(DocumentFont font)
    {
        var id = string.Create(CultureInfo.InvariantCulture, $"{font.Object.Number} {font.Object.Generation}");
        return font.Key is { } key ? $"{id} /{Written(key.Value)}" : id;
    }

    private static string ProgramOf(DocumentFont font) => font.Program switch
    {
        null => "-",
        { GlyphCount: { } count } program => string.Create(CultureInfo.InvariantCulture, $"{FormatName(program.Format)}, {count} {(count == 1 ? "glyph" : "glyphs")}"),
        var program => FormatName(program.Format),
    };

    /// <summary>The type, in the words of <c>pdffonts</c>.</summary>
    private static string TypeName(DocumentFontType type) => type switch
    {
        DocumentFontType.Unknown => "unknown",
        DocumentFontType.Type1 => "Type 1",
        DocumentFontType.Type1C => "Type 1C",
        DocumentFontType.Type1COpenType => "Type 1C (OT)",
        DocumentFontType.Type3 => "Type 3",
        DocumentFontType.TrueType => "TrueType",
        DocumentFontType.CidType0 => "CID Type 0",
        DocumentFontType.CidType0C => "CID Type 0C",
        DocumentFontType.CidType0COpenType => "CID Type 0C (OT)",
        DocumentFontType.CidTrueType => "CID TrueType",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Not a type of font."),
    };

    private static string FormatName(FontProgramFormat format) => format switch
    {
        FontProgramFormat.Unknown => "unknown",
        FontProgramFormat.Type1 => "Type 1",
        FontProgramFormat.Cff => "CFF",
        FontProgramFormat.TrueType => "TrueType",
        FontProgramFormat.OpenTypeCff => "OpenType (CFF)",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Not a format of font program."),
    };
}
