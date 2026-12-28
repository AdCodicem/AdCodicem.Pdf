using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Fonts;

/// <summary>What one face of a font states of itself: its names, its style, its metrics and the characters it draws.</summary>
/// <remarks>
/// Every length is in the face's own units, <see cref="UnitsPerEm"/> of them to the size the face is set at, upward from the
/// baseline. A face is immutable, and safe to share between threads.
/// </remarks>
public sealed class PdfFontFace
{
    internal PdfFontFace(PdfFontWeight weight, PdfFontWidth width, PdfFontPermissions permissions, PdfFontCoverage coverage)
    {
        Weight = weight;
        Width = width;
        Permissions = permissions;
        Coverage = coverage;
    }

    /// <summary>
    /// Gets the family the face belongs to, its typographic one before the one older applications group it under, in English where
    /// the face gives it in English; null where the face names none.
    /// </summary>
    public PdfFontFamily? Family { get; internal init; }

    /// <summary>Gets every name the face gives its family, <see cref="Family"/> first, in every language, each once.</summary>
    public IReadOnlyList<PdfFontFamily> FamilyNames { get; internal init; } = [];

    /// <summary>Gets the name of the face's style within its family, such as <c>Bold Italic</c>, chosen as <see cref="Family"/> is; null where it has none.</summary>
    public string? StyleName { get; internal init; }

    /// <summary>Gets every name the face gives its style, <see cref="StyleName"/> first, in every language, each once.</summary>
    public IReadOnlyList<string> StyleNames { get; internal init; } = [];

    /// <summary>Gets the face's PostScript name, such as <c>Inter-BoldItalic</c>; null where it has none.</summary>
    public string? PostScriptName { get; internal init; }

    /// <summary>Gets how heavy the face is.</summary>
    public PdfFontWeight Weight { get; }

    /// <summary>Gets how wide the face is.</summary>
    public PdfFontWidth Width { get; }

    /// <summary>Gets whether the face leans.</summary>
    public PdfFontSlope Slope { get; internal init; }

    /// <summary>Gets how many of the face's units the size it is set at holds: 1,000 and 2,048 are common.</summary>
    public int UnitsPerEm { get; internal init; }

    /// <summary>Gets how many glyphs the face holds, <c>.notdef</c> among them.</summary>
    public int GlyphCount { get; internal init; }

    /// <summary>Gets how far above the baseline a line of the face reaches.</summary>
    public int Ascender { get; internal init; }

    /// <summary>Gets where a line of the face ends below the baseline: negative, as a rule.</summary>
    public int Descender { get; internal init; }

    /// <summary>Gets the space the face asks for between a line and the next, beyond both.</summary>
    public int LineGap { get; internal init; }

    /// <summary>Gets the height of a flat capital letter, measured on H where the face does not state it; null where it has none.</summary>
    public int? CapHeight { get; internal init; }

    /// <summary>Gets the height of a flat small letter with no ascender, measured on x where the face does not state it; null where it has none.</summary>
    public int? XHeight { get; internal init; }

    /// <summary>Gets where the top of an underline goes: negative, as a rule.</summary>
    public int UnderlinePosition { get; internal init; }

    /// <summary>Gets how thick an underline is; 0 where the face does not state it.</summary>
    public int UnderlineThickness { get; internal init; }

    /// <summary>Gets where the top of a line struck through the text goes.</summary>
    public int StrikeoutPosition { get; internal init; }

    /// <summary>Gets how thick a line struck through the text is; 0 where the face does not state it.</summary>
    public int StrikeoutThickness { get; internal init; }

    /// <summary>Gets the angle the face leans at, in degrees counterclockwise from the vertical: negative for one that leans to the right.</summary>
    public double ItalicAngle { get; internal init; }

    /// <summary>Gets whether the face says that its glyphs all have one width.</summary>
    public bool IsMonospaced { get; internal init; }

    /// <summary>Gets the smallest rectangle that holds every glyph, as the face states it.</summary>
    public PdfRectangle BoundingBox { get; internal init; }

    /// <summary>Gets what the face states of its embedding in a document.</summary>
    public PdfFontPermissions Permissions { get; }

    /// <summary>Gets the characters the face has a glyph for.</summary>
    public PdfFontCoverage Coverage { get; }

    /// <summary>Gets whether the face is a font of symbols, whose glyph for an ordinary character is a sign that is not that character.</summary>
    internal bool IsSymbolic { get; init; }

    /// <summary>Gives the face as an application has it: what <paramref name="options"/> says of it, in place of what it says.</summary>
    internal PdfFontFace DescribedBy(PdfFontOptions options) => options == PdfFontOptions.Default
        ? this
        : new PdfFontFace(options.Weight ?? Weight, options.Width ?? Width, Permissions, Coverage)
        {
            Family = options.Family ?? Family,
            FamilyNames = options.Family is { } family ? [family] : FamilyNames,
            StyleName = StyleName,
            StyleNames = StyleNames,
            PostScriptName = PostScriptName,
            Slope = options.Slope ?? Slope,
            UnitsPerEm = UnitsPerEm,
            GlyphCount = GlyphCount,
            Ascender = Ascender,
            Descender = Descender,
            LineGap = LineGap,
            CapHeight = CapHeight,
            XHeight = XHeight,
            UnderlinePosition = UnderlinePosition,
            UnderlineThickness = UnderlineThickness,
            StrikeoutPosition = StrikeoutPosition,
            StrikeoutThickness = StrikeoutThickness,
            ItalicAngle = ItalicAngle,
            IsMonospaced = IsMonospaced,
            BoundingBox = BoundingBox,
            IsSymbolic = IsSymbolic,
        };
}
