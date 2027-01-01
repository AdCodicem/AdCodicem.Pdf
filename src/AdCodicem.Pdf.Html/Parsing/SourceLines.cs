namespace AdCodicem.Pdf.Html.Parsing;

/// <summary>Says which line and column of a text a character is at.</summary>
/// <remarks>
/// The parser of HTML counts both in 16 bits, and starts again past 65,535: a page minified in one line is longer. Nothing is read before a place is asked for, which a
/// text without a fault never is; each is then a binary search.
/// </remarks>
/// <param name="text">Gives the text.</param>
/// <param name="ends">The characters that each end a line, a carriage return and the line feed after it ending one.</param>
internal sealed class SourceLines(Func<string> text, string ends)
{
    /// <summary>What ends a line of HTML.</summary>
    public const string HtmlEnds = "\r\n";

    /// <summary>What ends a line of CSS.</summary>
    public const string CssEnds = "\r\n\f";

    /// <summary>The index each line starts at.</summary>
    private readonly Lazy<List<int>> _starts = new(() => StartsOf(text(), ends), LazyThreadSafetyMode.None);

    /// <summary>Gives the place of a character.</summary>
    /// <param name="index">Its index in the text.</param>
    /// <returns>Its line and its column, each from 1.</returns>
    public (int Line, int Column) PlaceOf(int index)
    {
        var found = _starts.Value.BinarySearch(index);
        var line = found >= 0 ? found : ~found - 1;
        return (line + 1, index - _starts.Value[line] + 1);
    }

    private static List<int> StartsOf(string text, string ends)
    {
        List<int> starts = [0];

        for (var start = 0; text.AsSpan(start).IndexOfAny(ends) is >= 0 and var length;)
        {
            var end = start + length;
            start = text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? end + 2 : end + 1;
            starts.Add(start);
        }

        return starts;
    }
}
