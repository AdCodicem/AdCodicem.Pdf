using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Names the parts of a split: each name safe on every file system, whatever the document's text holds, and given to one part
/// alone. The same parts and pattern give the same names.
/// </summary>
/// <param name="pattern">The pattern (<see cref="FileNamePattern"/>).</param>
/// <param name="count">How many parts there are, whose digits the indexes are padded to.</param>
internal sealed class SplitFileNames(string pattern, int count)
{
    /// <summary>The extension every name ends with.</summary>
    internal const string Extension = ".pdf";

    /// <summary>
    /// The most bytes a name takes in UTF-8, its extension apart: with it and a collision's suffix, under the 255 of the
    /// common file systems, which Windows counts in UTF-16 units, never more.
    /// </summary>
    internal const int MaxName = 200;

    /// <summary>The most bytes a title takes in a name, so that what the pattern sets after it stays.</summary>
    private const int MaxTitle = 120;

    /// <summary>The most bytes a label takes in a name.</summary>
    private const int MaxLabel = 40;

    /// <summary>The names given, without their extension; compared without regard to case, as Windows and macOS do.</summary>
    private readonly HashSet<string> _given = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The next suffix to try for a name met before, so that a thousand parts of one title cost a thousand tries.</summary>
    private readonly Dictionary<string, int> _next = new(StringComparer.OrdinalIgnoreCase);

    private readonly string _digits = "D" + count.ToString(CultureInfo.InvariantCulture).Length.ToString(CultureInfo.InvariantCulture);

    /// <summary>Gives what a name says of the page a part starts with: its label, or its number where it has none.</summary>
    public static string LabelOf(PdfPageLabels labels, int page)
    {
        var label = SplitPages.Label(labels, page);
        return label.Length > 0 ? label : (page + 1).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Gives the name of a part, and whether it is not what the pattern gave as it stands.</summary>
    /// <param name="index">The part's index, from 0.</param>
    /// <param name="title">The part's title, as the document gave it.</param>
    /// <param name="label">The part's first label, as the document gave it.</param>
    public (string Name, bool Changed) Give(int index, string title, string label)
    {
        var number = (index + 1).ToString(_digits, CultureInfo.InvariantCulture);
        var asked = FileNamePattern.Expand(pattern, number, title, label, nameof(pattern));
        var name = Trim(Cut(Uncut(pattern, number, title, label), MaxName));

        if (name.Length == 0)
        {
            name = number;
        }
        else if (IsDevice(name))
        {
            name = "_" + name;
        }

        if (!_given.Add(name))
        {
            name = Suffixed(name);
        }

        return (name + Extension, !string.Equals(name, asked, StringComparison.Ordinal));
    }

    /// <summary>Gives the name <paramref name="pattern"/> makes, before it is cut to <see cref="MaxName"/> bytes and told apart from the others.</summary>
    /// <remarks>
    /// The pattern's own text is checked for what no name may hold, but not for what it ends with, nor for its composition. It is
    /// composed before it is cut: composing may make a text longer.
    /// </remarks>
    public static string Uncut(string pattern, string number, string title, string label) =>
        FileNamePattern.Expand(pattern, number, Cut(Clean(title), MaxTitle), Cut(Clean(label), MaxLabel), nameof(pattern)).Normalize(NormalizationForm.FormC);

    private string Suffixed(string name)
    {
        var next = _next.GetValueOrDefault(name, 2);

        while (true)
        {
            var suffixed = string.Create(CultureInfo.InvariantCulture, $"{name}-{next++}");

            if (_given.Add(suffixed))
            {
                _next[name] = next;
                return suffixed;
            }
        }
    }

    /// <summary>
    /// Gives <paramref name="text"/> composed, without the characters no file name holds, or that hide what one reads as: those
    /// Windows reserves, controls, format characters such as the marks that turn the direction of text, halves of a surrogate
    /// pair, code points that are no character; each run of white space one space.
    /// </summary>
    private static string Clean(string text)
    {
        var clean = new StringBuilder(text.Length);
        var space = false;

        foreach (var rune in text.EnumerateRunes())
        {
            // A lone surrogate reads as U+FFFD, which is dropped with those the text holds.
            if (Rune.IsWhiteSpace(rune))
            {
                space = clean.Length > 0;
                continue;
            }

            if (rune == Rune.ReplacementChar
                || (rune.IsBmp && FileNamePattern.Reserved.Contains((char)rune.Value))
                || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.OtherNotAssigned or UnicodeCategory.PrivateUse)
            {
                continue;
            }

            if (space)
            {
                _ = clean.Append(' ');
                space = false;
            }

            _ = clean.Append(rune);
        }

        return clean.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Gives <paramref name="text"/> cut to <paramref name="most"/> bytes of UTF-8, at a character's end.</summary>
    private static string Cut(string text, int most)
    {
        var bytes = 0;
        var length = 0;

        foreach (var rune in text.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;

            if (bytes > most)
            {
                return text[..length];
            }

            length += rune.Utf16SequenceLength;
        }

        return text;
    }

    /// <summary>Gives <paramref name="name"/> without the white space around it, nor the periods Windows drops at its end.</summary>
    private static string Trim(string name) => name.TrimStart().TrimEnd(' ', '.');

    /// <summary>
    /// Tells whether <paramref name="name"/> is a Windows device's, which a file cannot take whatever its extension: the part
    /// before the first period counts.
    /// </summary>
    private static bool IsDevice(string name)
    {
        var period = name.IndexOf('.', StringComparison.Ordinal);
        var stem = (period < 0 ? name : name[..period]).TrimEnd().ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
            || (stem.Length == 4 && stem[..3] is "COM" or "LPT" && stem[3] is (>= '0' and <= '9') or '¹' or '²' or '³');
    }
}
