namespace AdCodicem.Pdf.Html.Text;

/// <summary>Gives a shaper the languages it knows apart.</summary>
/// <remarks>HarfBuzz keeps every name of a language it is given until the process ends, and looks through them at each new one: what a document writes never reaches it.</remarks>
internal static class ShapingLanguage
{
    /// <summary>Gives what a font is asked of a language: its first subtag, two or three letters, and the script of Chinese, which its characters are drawn by.</summary>
    /// <param name="language">The language, as a document writes it.</param>
    /// <returns>The language, in lowercase, one of some eighteen thousand; empty for none.</returns>
    public static string Of(string language)
    {
        var end = language.AsSpan().IndexOf('-');
        var primary = language.AsSpan(0, end < 0 ? language.Length : end);

        if (primary.Length is not (2 or 3) || primary.ContainsAnyExcept(Letters))
        {
            return "";
        }

        if (!primary.Equals("zh", StringComparison.OrdinalIgnoreCase))
        {
            return primary.Length == language.Length && !primary.ContainsAnyInRange('A', 'Z') ? language : primary.ToString().ToLowerInvariant();
        }

        foreach (var (subtag, name) in Chinese)
        {
            if (HasSubtag(language, subtag))
            {
                return name;
            }
        }

        return "zh";
    }

    private static readonly System.Buffers.SearchValues<char> Letters = System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

    private static readonly (string Subtag, string Name)[] Chinese = [("hk", "zh-hk"), ("mo", "zh-hk"), ("hant", "zh-hant"), ("tw", "zh-hant"), ("hans", "zh-hans")];

    private static bool HasSubtag(ReadOnlySpan<char> language, string subtag)
    {
        foreach (var part in language.Split('-'))
        {
            if (language[part].Equals(subtag, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
