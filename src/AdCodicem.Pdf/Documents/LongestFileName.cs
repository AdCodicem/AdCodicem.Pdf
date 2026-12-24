using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Stands for the names of the files of a split by size before its parts are known: names that take, written in a link, as many
/// bytes as the longest a part may have, whichever page it starts with and however many there are.
/// </summary>
/// <param name="length">How many characters the names have.</param>
internal sealed class LongestFileName(int length)
{
    /// <summary>
    /// Finds how long the longest name <paramref name="pattern"/> gives a part of a document of <paramref name="count"/> pages
    /// may be, written: a little longer than any where names are cut, never shorter.
    /// </summary>
    /// <param name="pattern">The pattern (<see cref="FileNamePattern"/>).</param>
    /// <param name="count">How many pages the document has, which it has no more parts than.</param>
    /// <param name="labels">The labels of the pages.</param>
    public static LongestFileName Of(string pattern, int count, PdfPageLabels labels)
    {
        // Given to as many parts as there can be, so that names alike take the longest suffix they may.
        var names = new SplitFileNames(pattern, count);
        var untitled = new SplitFileNames(pattern, count);
        var title = SplitPages.Numbered(count - 2, count).Title;
        var (longest, escaped, wide) = (0, 0, false);

        for (var page = 0; page < count; page++)
        {
            // Of the text a name is cut to, the longest title leaves the most characters, and none leaves the most of the
            // pattern and the label, whose characters say how it is written.
            var label = SplitFileNames.LabelOf(labels, page);
            longest = Math.Max(longest, names.Give(count - 1, title, label).Name.Length);
            var bare = untitled.Give(count - 1, string.Empty, label).Name;
            escaped = Math.Max(escaped, bare.AsSpan().Count('(') + bare.AsSpan().Count(')'));
            wide |= PdfString.FromText(bare).IsHexadecimal;
        }

        // In UTF-16 with its mark, two digits a byte, where a character is not in PDFDocEncoding; else a byte a character.
        return new LongestFileName(wide ? 2 * (2 + (2 * longest)) : longest + escaped);
    }

    /// <summary>
    /// Gives a name for the file that holds page <paramref name="page"/>, the same each time: of letters and digits drawn from
    /// the page's number, so that no compression makes it shorter than a name that says something.
    /// </summary>
    public string For(int page) => string.Create(length, (uint)page, static (name, seed) =>
    {
        const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

        for (var i = 0; i < name.Length; i++)
        {
            seed = (seed * 1_664_525) + 1_013_904_223;
            name[i] = letters[(int)(seed >> 26)];
        }
    });
}
