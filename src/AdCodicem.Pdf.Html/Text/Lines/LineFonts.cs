using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>Gives what the lines of a document need of its fonts, and the short texts they add: a hyphen, an ellipsis. What was asked for is kept, as much of it as a document has.</summary>
/// <param name="fonts">The fonts.</param>
/// <param name="shaper">What makes glyphs.</param>
internal sealed class LineFonts(IPdfFontRegistry fonts, TextShaper shaper)
{
    /// <summary>How many of each are kept at most.</summary>
    internal const int MostKept = 1024;

    /// <summary>How long what a style has written at the end of a line may be, in UTF-16 units: a longer one would be written again on each, and the usual sign is in its place.</summary>
    /// <remarks>No guard (ADR 34): it bounds a sign and no text of the document. CSS Text 4 lets a user agent limit that of <c>hyphenate-character</c>.</remarks>
    internal const int LongestMark = 32;

    private const string Hyphen = "\u2010";

    private readonly Dictionary<StyleGroup, LineFont> _fonts = [];
    private readonly Dictionary<(StyleGroup Font, string Text, string Language, bool IsRightToLeft, bool IsSoft), IReadOnlyList<TextRun>> _texts = [];

    /// <summary>Gets how many fonts are kept, and how many texts.</summary>
    internal (int Fonts, int Texts) Kept => (_fonts.Count, _texts.Count);

    /// <summary>Gives the font of a style: the first it names that has a space (CSS Fonts 4, section 5.3), whatever its letters are drawn by.</summary>
    /// <param name="style">The style.</param>
    /// <returns>The font.</returns>
    public LineFont Of(ComputedStyle style)
    {
        var group = style[StyleGroupId.Font];

        if (!_fonts.TryGetValue(group, out var font))
        {
            if (_fonts.Count == MostKept)
            {
                _fonts.Clear();
            }

            _fonts.Add(group, font = LineFont.Of(fonts.Resolve(" ", RegisteredFontMeasures.ToTextFont(style.Font))[0].Face, style.Font.FontSize));
        }

        return font;
    }

    /// <summary>Gives how high a line of a style is asked to be.</summary>
    /// <param name="style">The style.</param>
    /// <param name="font">The font its letters are in.</param>
    /// <returns>The height, in CSS pixels.</returns>
    public static double LineHeightOf(ComputedStyle style, LineFont font) => style.Font.LineHeight switch
    {
        LengthValue length => length.Pixels,
        NumberValue times => times.Number * style.Font.FontSize,
        _ => font.LineHeight,
    };

    /// <summary>Gives the glyphs of a short text that no element has.</summary>
    /// <param name="text">The text.</param>
    /// <param name="otherwise">What is written where the fonts lack it.</param>
    /// <param name="style">The style it is in.</param>
    /// <param name="language">Its language.</param>
    /// <param name="isRightToLeft">Whether it is read from right to left, but for what it has of another direction.</param>
    /// <returns>Its glyphs, from left to right.</returns>
    public IReadOnlyList<TextRun> Write(string text, string otherwise, ComputedStyle style, string language, bool isRightToLeft = false) => Write(text, otherwise, style, language, isRightToLeft, isSoft: false);

    /// <summary>Gives the hyphen of a word that is cut where a soft one is: a reader of the document finds the soft one, and so the word whole.</summary>
    /// <param name="style">The style of the word.</param>
    /// <param name="language">Its language.</param>
    /// <param name="isRightToLeft">Whether the word is read from right to left.</param>
    /// <returns>Its glyphs.</returns>
    public IReadOnlyList<TextRun> HyphenOf(ComputedStyle style, string language, bool isRightToLeft = false) => style.Text.HyphenateCharacter is StringValue { Text: { Length: <= LongestMark } text }
        ? Write(text, text, style, language, isRightToLeft, isSoft: true)
        : Write(Hyphen, "-", style, language, isRightToLeft, isSoft: true);

    /// <summary>Gives how wide some runs are.</summary>
    /// <param name="runs">The runs.</param>
    /// <returns>Their width, in CSS pixels.</returns>
    public static double WidthOf(IReadOnlyList<TextRun> runs)
    {
        var width = 0d;

        for (var index = 0; index < runs.Count; index++)
        {
            width += runs[index].Width;
        }

        return width;
    }

    private IReadOnlyList<TextRun> Write(string text, string otherwise, ComputedStyle style, string language, bool isRightToLeft, bool isSoft)
    {
        if (text.Length == 0)
        {
            return [];
        }

        var key = (style[StyleGroupId.Font], text, language, isRightToLeft, isSoft);

        if (_texts.TryGetValue(key, out var known))
        {
            return known;
        }

        var runs = Shape(text, style, language, isRightToLeft);

        if (text != otherwise && runs.Exists(static run => run.IsMissing))
        {
            runs = Shape(otherwise, style, language, isRightToLeft);
        }

        for (var index = 0; isSoft && index < runs.Count; index++)
        {
            // Nothing comes after it that its letters would be spaced from.
            runs[index] = runs[index] with { Length = 1, LetterSpacing = 0, Shaped = runs[index].Shaped.As("\u00AD") };
        }

        if (_texts.Count == MostKept)
        {
            _texts.Clear();
        }

        _texts.Add(key, runs);

        return runs;
    }

    private List<TextRun> Shape(string text, ComputedStyle style, string language, bool isRightToLeft)
    {
        var runs = new List<TextRun>();
        var levels = new byte[text.Length];
        BidiLevels.Resolve(text, isRightToLeft ? BidiDirection.RightToLeft : BidiDirection.LeftToRight, levels, out _);
        shaper.Shape(text.AsMemory(), levels, [new TextPart(text.Length, style, language)], runs);

        if (runs.Count < 2)
        {
            return runs;
        }

        using var line = new BidiLine();
        var ordered = new List<TextRun>(runs.Count);

        foreach (var run in line.Order([.. runs.Select(static run => run.Level)]))
        {
            ordered.Add(runs[run]);
        }

        return ordered;
    }
}
