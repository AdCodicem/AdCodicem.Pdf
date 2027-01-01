namespace AdCodicem.Pdf.Html.Text;

/// <summary>What became of a font's tables of layout for a text.</summary>
internal enum LayoutUse
{
    /// <summary>They were used, or the font has none.</summary>
    Whole,

    /// <summary>They asked for more than <see cref="ShapingLimit"/> lets them: the text was shaped without them, or some of its marks were not placed.</summary>
    OverLimit,

    /// <summary>They drew nothing for a text that shows: it was shaped without them.</summary>
    Unsound,
}
