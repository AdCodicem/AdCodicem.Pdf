using System.Collections.ObjectModel;
using System.Globalization;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A document's page labels (ISO 32000-1, 12.4.2): the ranges of its <c>/PageLabels</c> number tree, and the label each page
/// shows in a viewer.
/// </summary>
/// <remarks>
/// <para>
/// A page's label is its range's prefix followed by its number in the range's style: decimal, Roman numerals — past 3,999,
/// one <c>M</c> more for each thousand, as pdf.js writes them —, or letters, A to Z then AA to ZZ then AAA, the letter
/// repeated rather than counted in base 26. A page before the first range has an empty label, which is what a range with
/// no style and no prefix gives; with no range at all, each page shows its number from 1, as a viewer does for a document
/// without labels.
/// </para>
/// <para>
/// A label is at most <see cref="PdfReaderLimits.MaxPageLabelLength"/> characters: a range numbering from a huge
/// <c>/St</c> in letters or Roman numerals asks for millions, and the rest is cut. The labels of a document
/// (<see cref="IPdfPageCollection.Labels"/>) are cut at its reader's guard, which reports reaching it; those a caller makes at
/// the default guard's.
/// </para>
/// </remarks>
public sealed class PdfPageLabels
{
    private static readonly string[] RomanDigits =
    [
        "", "C", "CC", "CCC", "CD", "D", "DC", "DCC", "DCCC", "CM",
        "", "X", "XX", "XXX", "XL", "L", "LX", "LXX", "LXXX", "XC",
        "", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX",
    ];

    /// <summary>The most characters a string holds: what <see cref="PdfReaderLimits.MaxPageLabelLength"/> is taken as above it.</summary>
    internal const int MaxStringLength = 0x3FFF_FFDF;

    private readonly PdfPageLabelRange[] _ranges;
    private readonly int _maxLength;

    /// <summary>Initializes the labels of <paramref name="ranges"/>, which start at increasing pages.</summary>
    /// <param name="ranges">The ranges, each starting past the one before it; none for a document without labels.</param>
    /// <exception cref="ArgumentNullException"><paramref name="ranges"/> is null, or holds a null range.</exception>
    /// <exception cref="ArgumentException">A range does not start past the one before it.</exception>
    public PdfPageLabels(IEnumerable<PdfPageLabelRange> ranges)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        PdfPageLabelRange[] copied = [.. ranges];

        for (var at = 0; at < copied.Length; at++)
        {
            ArgumentNullException.ThrowIfNull(copied[at], nameof(ranges));

            if (at > 0 && copied[at].StartIndex <= copied[at - 1].StartIndex)
            {
                throw new ArgumentException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The range at page {(int)copied[at].StartIndex} does not start past the one before it, at page {(int)copied[at - 1].StartIndex}: ranges start at increasing pages."),
                    nameof(ranges));
            }
        }

        _ranges = copied;
        _maxLength = PdfReaderLimits.Default.MaxPageLabelLength;
        Ranges = Array.AsReadOnly(_ranges);
    }

    /// <summary>Initializes the labels of ranges already checked, cut at <paramref name="maxLength"/> characters.</summary>
    internal PdfPageLabels(PdfPageLabelRange[] ranges, int maxLength)
    {
        _ranges = ranges;
        _maxLength = maxLength;
        Ranges = Array.AsReadOnly(_ranges);
    }

    /// <summary>Gets the labels of a document that has none: each page shows its number from 1.</summary>
    public static PdfPageLabels None { get; } = new([], PdfReaderLimits.Default.MaxPageLabelLength);

    /// <summary>Gets the ranges, in the order of their first pages; empty for a document without labels.</summary>
    public ReadOnlyCollection<PdfPageLabelRange> Ranges { get; }

    /// <summary>Gets the label page <paramref name="index"/> shows.</summary>
    /// <param name="index">The page's index.</param>
    /// <returns>The label: empty before the first range, the page's number from 1 where there is no range.</returns>
    public string GetLabel(PdfPageIndex index) => Format(LabelAt(index), _maxLength);

    /// <summary>
    /// Adds to each label of <paramref name="labels"/>, one at least, the pages that show it, in order, in one pass over
    /// <paramref name="count"/> pages; a page's label is made only where its length is one of theirs.
    /// </summary>
    internal void Find(Dictionary<string, List<int>> labels, int count)
    {
        // Whether a label sought has each length: they come from a selection's text, which is bounded.
        var lengths = new bool[labels.Keys.Max(label => label.Length) + 2];

        foreach (var label in labels.Keys)
        {
            lengths[label.Length] = true;

            // A label cut within a surrogate pair is one character shorter than the bound (Format).
            lengths[label.Length + 1] |= label.Length == _maxLength - 1;
        }

        for (var page = 0; page < count; page++)
        {
            var own = LabelAt(page);
            var length = Math.Min(Length(own), _maxLength);

            if (length < lengths.Length && lengths[length] && labels.TryGetValue(Format(own, _maxLength), out var pages))
            {
                pages.Add(page);
            }
        }
    }

    /// <summary>Gives the label of page <paramref name="index"/>, materialized.</summary>
    internal PageLabel LabelAt(int index)
    {
        if (_ranges.Length == 0)
        {
            return new PageLabel(PdfPageLabelStyle.Decimal, string.Empty, index + 1L);
        }

        // The last range that starts at or before the page.
        int low = 0, high = _ranges.Length - 1, found = -1;

        while (low <= high)
        {
            var middle = low + ((high - low) / 2);

            if (_ranges[middle].StartIndex <= index)
            {
                found = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        if (found < 0)
        {
            return PageLabel.Empty;
        }

        var range = _ranges[found];
        return Start(range).After(index - (int)range.StartIndex);
    }

    /// <summary>Gives the label of <paramref name="range"/>'s first page.</summary>
    internal static PageLabel Start(PdfPageLabelRange range) =>
        range.Style == PdfPageLabelStyle.None
            ? new PageLabel(PdfPageLabelStyle.None, range.Prefix, 1)
            : new PageLabel(range.Style, range.Prefix, range.FirstNumber);

    /// <summary>Gives how many characters <paramref name="label"/> is written in, uncut: its prefix's and its number's.</summary>
    internal static long Length(PageLabel label) => label.Prefix.Length + label.Style switch
    {
        PdfPageLabelStyle.Decimal => Digits(label.Number),
        PdfPageLabelStyle.UpperRoman or PdfPageLabelStyle.LowerRoman => (label.Number / 1000) + Roman(label.Number % 1000, default),
        PdfPageLabelStyle.UpperLetters or PdfPageLabelStyle.LowerLetters => ((label.Number - 1) / 26) + 1,
        _ => 0,
    };

    /// <summary>
    /// Gives how many characters the longest of <paramref name="count"/> labels from <paramref name="first"/> on, as a range
    /// gives them, is written in, uncut.
    /// </summary>
    internal static long Longest(PageLabel first, int count)
    {
        var last = first.After(count - 1L);

        if (first.Style is not (PdfPageLabelStyle.UpperRoman or PdfPageLabelStyle.LowerRoman))
        {
            // Digits and repeated letters only grow with the number.
            return Length(last);
        }

        // Roman numerals do not (VIII, then IX). A number 13,000 or more below the last, though, has at least 13 thousands
        // fewer, and its rest at most 12 numerals (DCCCLXXXVIII): it is shorter than the last.
        var from = Math.Max(first.Number, last.Number - 12_999);
        var longest = 0L;

        for (var offset = 0L; offset <= last.Number - from; offset++)
        {
            longest = Math.Max(longest, Length(first with { Number = from + offset }));
        }

        return longest;
    }

    /// <summary>
    /// Writes <paramref name="label"/>, cut at <paramref name="maxLength"/> characters, or one fewer where the cut would split
    /// a pair of UTF-16 surrogates in the prefix.
    /// </summary>
    internal static string Format(PageLabel label, int maxLength)
    {
        var length = (int)Math.Min(Length(label), maxLength);

        // A prefix holds no lone surrogate (PdfPageLabelRange): one that ends the text kept was cut from its pair.
        if (length > 0 && length <= label.Prefix.Length && char.IsHighSurrogate(label.Prefix[length - 1]))
        {
            length--;
        }

        if (length == 0)
        {
            return string.Empty;
        }

        return string.Create(length, label, static (text, label) =>
        {
            var written = Copy(label.Prefix, text);
            var rest = text[written..];

            switch (label.Style)
            {
                case PdfPageLabelStyle.Decimal:
                    Span<char> digits = stackalloc char[20];
                    _ = label.Number.TryFormat(digits, out var count, default, CultureInfo.InvariantCulture);
                    _ = Copy(digits[..count], rest);
                    break;

                case PdfPageLabelStyle.UpperRoman or PdfPageLabelStyle.LowerRoman:
                    var thousands = (int)Math.Min(label.Number / 1000, rest.Length);
                    rest[..thousands].Fill('M');
                    _ = Roman(label.Number % 1000, rest[thousands..]);

                    if (label.Style == PdfPageLabelStyle.LowerRoman)
                    {
                        // Every numeral is an ASCII capital, which the bit 0x20 makes small.
                        for (var at = 0; at < rest.Length; at++)
                        {
                            rest[at] = (char)(rest[at] | 0x20);
                        }
                    }

                    break;

                case PdfPageLabelStyle.UpperLetters or PdfPageLabelStyle.LowerLetters:
                    var letter = (char)((label.Style == PdfPageLabelStyle.UpperLetters ? 'A' : 'a') + ((label.Number - 1) % 26));
                    rest.Fill(letter);
                    break;
            }
        });
    }

    /// <summary>Copies what fits of <paramref name="source"/> into <paramref name="destination"/>.</summary>
    /// <returns>How many characters were copied.</returns>
    private static int Copy(ReadOnlySpan<char> source, Span<char> destination)
    {
        var count = Math.Min(source.Length, destination.Length);
        source[..count].CopyTo(destination);
        return count;
    }

    /// <summary>
    /// Writes what fits of <paramref name="number"/>, below 1,000, in uppercase Roman numerals into
    /// <paramref name="destination"/>; with an empty destination, only counts them.
    /// </summary>
    /// <returns>How many characters the numerals take.</returns>
    private static int Roman(long number, Span<char> destination)
    {
        var length = 0;
        var hundreds = RomanDigits[(int)(number / 100)];
        var tens = RomanDigits[10 + (int)(number / 10 % 10)];
        var ones = RomanDigits[20 + (int)(number % 10)];

        foreach (var part in (ReadOnlySpan<string>)[hundreds, tens, ones])
        {
            if (!destination.IsEmpty)
            {
                _ = Copy(part, destination[Math.Min(length, destination.Length)..]);
            }

            length += part.Length;
        }

        return length;
    }

    private static int Digits(long number)
    {
        var digits = 1;

        while (number >= 10)
        {
            number /= 10;
            digits++;
        }

        return digits;
    }
}
