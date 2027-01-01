namespace AdCodicem.Pdf.Html.Text;

/// <summary>What the style of a text asks of the ends of its lines.</summary>
/// <param name="Word">Where its letters may be parted.</param>
/// <param name="Strictness">How strictly signs are kept from the ends of a line.</param>
/// <param name="IgnoresSoftHyphens">Whether a soft hyphen parts no word: <c>hyphens: none</c>.</param>
/// <param name="IsChineseOrJapanese">Whether the writing system of its language is Chinese or Japanese, which the looser rules ask.</param>
internal readonly record struct LineBreakStyle(
    WordBreak Word = WordBreak.Normal,
    LineStrictness Strictness = LineStrictness.Normal,
    bool IgnoresSoftHyphens = false,
    bool IsChineseOrJapanese = false);
