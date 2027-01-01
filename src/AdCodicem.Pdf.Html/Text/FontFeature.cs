namespace AdCodicem.Pdf.Html.Text;

/// <summary>An OpenType feature, and what it is set to.</summary>
/// <param name="Tag">Its tag, as the number its four characters make.</param>
/// <param name="Value">0 to turn it off, 1 to turn it on, or which of its forms.</param>
internal readonly record struct FontFeature(uint Tag, uint Value)
{
    /// <summary>Gives the number of a tag.</summary>
    /// <param name="tag">The tag: four characters of ASCII.</param>
    /// <returns>The number.</returns>
    public static uint TagOf(ReadOnlySpan<char> tag) => ((uint)tag[0] << 24) | ((uint)tag[1] << 16) | ((uint)tag[2] << 8) | tag[3];
}
