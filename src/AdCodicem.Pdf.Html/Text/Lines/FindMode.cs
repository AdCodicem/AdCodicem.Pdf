namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>What the end of a line is looked for to be.</summary>
internal enum FindMode
{
    /// <summary>The last place it may end at where it fits.</summary>
    Line,

    /// <summary>The first place it may end at, for the least width the text can do with.</summary>
    Least,

    /// <summary>The last character that fits, the rest being hidden.</summary>
    Clip,
}
