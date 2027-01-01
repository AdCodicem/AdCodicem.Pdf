namespace AdCodicem.Pdf.Html.Css;

/// <summary>Compares the values of attributes and the languages as selectors do, where only the case of ASCII letters is ever set aside.</summary>
internal static class CssText
{
    /// <summary>Gives whether two texts are the same.</summary>
    /// <param name="left">A text.</param>
    /// <param name="right">Another.</param>
    /// <param name="ignoresCase">Whether the case of ASCII letters is set aside.</param>
    /// <returns>Whether they are.</returns>
    internal static bool AreEqual(ReadOnlySpan<char> left, ReadOnlySpan<char> right, bool ignoresCase)
    {
        if (!ignoresCase)
        {
            return left.SequenceEqual(right);
        }

        if (left.Length != right.Length)
        {
            return false;
        }

        for (var i = 0; i < left.Length; i++)
        {
            if (left[i] != right[i] && (!char.IsAsciiLetter(left[i]) || (left[i] ^ right[i]) != 0x20))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gives whether a text starts with another.</summary>
    /// <param name="text">The text.</param>
    /// <param name="start">Its start.</param>
    /// <param name="ignoresCase">Whether the case of ASCII letters is set aside.</param>
    /// <returns>Whether it does.</returns>
    internal static bool StartsWith(ReadOnlySpan<char> text, ReadOnlySpan<char> start, bool ignoresCase) =>
        text.Length >= start.Length && AreEqual(text[..start.Length], start, ignoresCase);

    /// <summary>Gives whether a text has another in it.</summary>
    /// <param name="text">The text.</param>
    /// <param name="part">The other.</param>
    /// <param name="ignoresCase">Whether the case of ASCII letters is set aside.</param>
    /// <returns>Whether it has.</returns>
    internal static bool Has(ReadOnlySpan<char> text, ReadOnlySpan<char> part, bool ignoresCase)
    {
        if (!ignoresCase)
        {
            return text.Contains(part, StringComparison.Ordinal);
        }

        for (var i = 0; i <= text.Length - part.Length; i++)
        {
            if (AreEqual(text.Slice(i, part.Length), part, ignoresCase: true))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gives whether a text is a list, with white space between, that has a word, which is not empty and has no white space.</summary>
    /// <param name="text">The text.</param>
    /// <param name="word">The word.</param>
    /// <param name="ignoresCase">Whether the case of ASCII letters is set aside.</param>
    /// <returns>Whether it has.</returns>
    internal static bool HasWord(ReadOnlySpan<char> text, ReadOnlySpan<char> word, bool ignoresCase)
    {
        foreach (var range in text.SplitAny(" \t\n\r\f"))
        {
            if (AreEqual(text[range], word, ignoresCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gives whether a language is in a range, by the extended filtering of RFC 4647 (section 3.3.2), as Selectors 4 asks (section 7.2), of both
    /// as they are written rather than in a canonical form: an empty range is the language that is not known, which no other range has.
    /// </summary>
    /// <param name="language">The language: <c>de-Latn-CH</c>.</param>
    /// <param name="range">The range: <c>de-CH</c>, <c>*-CH</c>.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsInLanguage(ReadOnlySpan<char> language, ReadOnlySpan<char> range)
    {
        if (language.IsEmpty || range.IsEmpty)
        {
            return language.IsEmpty && range.IsEmpty;
        }

        var tags = language.Split('-');
        var asked = range.Split('-');
        tags.MoveNext();
        asked.MoveNext();

        if (range[asked.Current] is not "*" && !AreEqual(language[tags.Current], range[asked.Current], ignoresCase: true))
        {
            return false;
        }

        while (asked.MoveNext())
        {
            var tag = range[asked.Current];

            if (tag is "*")
            {
                continue;
            }

            // What the range does not ask is passed, but for an extension, which a letter alone starts.
            do
            {
                if (!tags.MoveNext())
                {
                    return false;
                }

                if (AreEqual(language[tags.Current], tag, ignoresCase: true))
                {
                    break;
                }

                if (language[tags.Current].Length == 1)
                {
                    return false;
                }
            }
            while (true);
        }

        return true;
    }
}
