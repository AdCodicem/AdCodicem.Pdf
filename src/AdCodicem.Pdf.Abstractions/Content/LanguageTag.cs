namespace AdCodicem.Pdf.Content;

/// <summary>The tags a language is said by.</summary>
internal static class LanguageTag
{
    public static bool IsTag(string value)
    {
        var length = 0;

        foreach (var character in value)
        {
            length = char.IsAsciiLetterOrDigit(character) ? length + 1 : character == '-' && length > 0 ? 0 : int.MaxValue;

            if (length > 8)
            {
                return false;
            }
        }

        return length > 0;
    }
}
