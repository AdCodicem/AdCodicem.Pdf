using System.Text;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// An edit of content by names: a section whose property list is <c>R</c> is taken out, <c>U</c> unwrapped, <c>N</c> named <c>M</c>, one whose name is a <c>K</c> and a number
/// has that number in the structure tree, and the XObject <c>Gone</c> is not drawn; with four fonts, and what holds the result to a viewer's.
/// </summary>
/// <param name="resources">The fonts of a page, or null for four of its own.</param>
internal sealed partial class EditedContent(PdfDictionary? resources = null) : IPdfContentEdit
{
    private static readonly Dictionary<string, (string Dictionary, ReferencePainter.FontModel Model)> Known = new(StringComparer.Ordinal)
    {
        ["F1"] = ("<< /Subtype /TrueType /FirstChar 32 /LastChar 99 /Widths [250" + string.Concat(Enumerable.Repeat(" 0", 64)) + " 500 600 333.3] /FontDescriptor << /MissingWidth 700 >> >>",
            ReferencePainter.FontModel.Of(1, false, code => code switch { 32 => 0.25, > 32 and < 97 => 0, 97 => 0.5, 98 => 0.6, 99 => 0.3333, _ => 0.7 })),
        ["F2"] = ("<< /Subtype /Type0 /Encoding /Identity-H /DescendantFonts [<< /DW 400 /W [24930 [900 100] 8224 8226 50] >>] >>",
            ReferencePainter.FontModel.Of(2, false, code => code switch { 24930 => 0.9, 24931 => 0.1, >= 8224 and <= 8226 => 0.05, _ => 0.4 })),
        ["V"] = ("<< /Subtype /Type0 /Encoding /Identity-V /DescendantFonts [<< /DW2 [880 -900] /W2 [24930 [-300 0 0] 8224 8226 -50 1 2] >>] >>",
            ReferencePainter.FontModel.Of(2, true, code => code switch { 24930 => -0.3, >= 8224 and <= 8226 => -0.05, _ => -0.9 })),
        ["T3"] = ("<< /Subtype /Type3 /FontMatrix [0.01 0 0 0.01 0 0] /FirstChar 97 /Widths [50 20] >>",
            ReferencePainter.FontModel.Of(1, false, code => code switch { 97 => 0.5, 98 => 0.2, _ => 0 })),
    };

    private readonly Dictionary<PdfName, ShownFont> _fonts = Known.ToDictionary(font => PdfName.Get(font.Key), font => ShownFont.Of((PdfDictionary)new PdfObjectParser(Encoding.Latin1.GetBytes(font.Value.Dictionary)).ParseObject()));

    private readonly PdfResourceFonts? _page = resources is null ? null : new PdfResourceFonts(resources, new ShownFonts(static _ => { }));

    public PdfContentSection SectionOf(PdfName tag, PdfName properties) => properties.Value switch
    {
        "R" => PdfContentSection.Removed,
        "U" => PdfContentSection.Unwrapped,
        _ => PdfContentSection.Kept,
    };

    public int? MarkOf(PdfName properties) => properties.Value.StartsWith('K') ? properties.Value[1] - '0' : null;

    public bool Draws(PdfName name) => name.Value != "Gone";

    public ShownFont? Font(PdfName name) => _page is null ? _fonts.GetValueOrDefault(name) : _page.Font(name);

    public (ShownFont? Font, double Size)? StateFont(PdfName name) => _page is not null ? _page.StateFont(name) : name.Value == "GF" ? (_fonts[PdfName.Get("F1")], 5) : null;

    /// <summary>Edits <paramref name="content"/>.</summary>
    public static PdfContentEdited Edit(string content, PdfDiagnostics? diagnostics = null) => Edit(Encoding.Latin1.GetBytes(content), diagnostics);

    /// <summary>Edits <paramref name="content"/>.</summary>
    public static PdfContentEdited Edit(ReadOnlyMemory<byte> content, PdfDiagnostics? diagnostics = null, PdfDictionary? resources = null) =>
        PdfContentEditor.Edit(content, new EditedContent(resources), PdfContentTextState.Initial, diagnostics ?? new PdfDiagnostics());

    /// <summary>Says how what <paramref name="edited"/> paints differs from what a viewer that hides the sections taken out paints of <paramref name="content"/>; null where it does not.</summary>
    public static string? Difference(ReadOnlyMemory<byte> content, PdfContentEdited edited, PdfDictionary? resources = null)
    {
        if (edited is not PdfContentEdited.Rewritten rewritten)
        {
            return null;
        }

        var before = Paint(content, isEdited: false, resources);
        var after = Paint(rewritten.Patch.Apply(content.Span), isEdited: true, resources);

        // The distance text taken out moved is written as a TJ of a number, after an empty string where text runs down, which shows nothing.
        after.Operations.RemoveAll(painted => IsMove(painted.What));
        before.Operations.RemoveAll(painted => IsMove(painted.What));

        for (var i = 0; i < Math.Min(before.Operations.Count, after.Operations.Count); i++)
        {
            var (expected, found) = (before.Operations[i], after.Operations[i]);

            if (expected.What != found.What)
            {
                return $"operation {i} is\n{found.What}\nrather than\n{expected.What}";
            }

            if (!rewritten.IsTextGuessed && expected.Text is { } place && !place.Zip(found.Text!, (a, b) => Math.Abs(a - b) <= 1e-4 * Math.Max(1, Math.Abs(a))).All(near => near))
            {
                return $"operation {i}, {found.What}, is at {string.Join(' ', found.Text!)} rather than {string.Join(' ', place)}";
            }
        }

        return before.Operations.Count != after.Operations.Count ? $"{after.Operations.Count} operations are painted rather than {before.Operations.Count}"
            : before.End != after.End ? $"it ends with\n{after.End}\nrather than\n{before.End}"
            : null;
    }

    internal static bool IsMove(string what) => Move().IsMatch(what.Split('|')[1]);

    /// <summary>Matches a number shown alone, or after a string of nothing.</summary>
    [GeneratedRegex(@"^\[(s )?n[0-9a-f]+\] TJ$")]
    private static partial Regex Move();

    private static ReferencePainter Paint(ReadOnlyMemory<byte> content, bool isEdited, PdfDictionary? resources)
    {
        // What a page's fonts say is checked against other tools; here, that the text goes as far once written as it did.
        var page = new PdfResourceFonts(resources, new ShownFonts(static _ => { }));
        return ReferencePainter.Paint(
            content,
            (_, properties) => isEdited ? new(true, properties) : properties switch
            {
                "R" => new(false, null),
                "U" => new(true, null),
                _ => new(true, properties),
            },
            name => isEdited || name != "Gone",
            name => resources is null ? Known.TryGetValue(name, out var font) ? font.Model : null : page.Font(PdfName.Get(name)) is { } shown ? ModelOf(shown) : null);
    }

    internal static ReferencePainter.FontModel ModelOf(ShownFont font) => new(font.IsVertical, bytes =>
    {
        var advance = font.Measure(bytes);
        return (advance.Glyphs, advance.Characters, advance.Spaces);
    });
}
