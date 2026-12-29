using System.Diagnostics;
using System.Globalization;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The Bates numbers one call gave the pages of a document: consecutive, in the order of the pages, and each its page's from then on,
/// wherever an edit moves it.
/// </summary>
/// <remarks>What it holds for a page is two integers, whatever the numbers' text.</remarks>
internal sealed class PageNumbers
{
    private readonly int[] _pages;
    private readonly int[] _places;
    private readonly PdfBatesRange _range;

    /// <summary>The prefix the last label had, with its zeros, for <see cref="_padded"/> digits: labels share it.</summary>
    private string _prefix = string.Empty;
    private int _padded;

    /// <summary>Numbers pages.</summary>
    /// <param name="pages">The number of each page's object, each once, in the order of the pages.</param>
    /// <param name="range">Their numbers, as many as the pages.</param>
    public PageNumbers(ReadOnlySpan<int> pages, PdfBatesRange range)
    {
        Debug.Assert(pages.Length == range.Count, "Each page has a number.");
        _range = range;
        _pages = pages.ToArray();
        _places = new int[_pages.Length];

        for (var i = 0; i < _places.Length; i++)
        {
            _places[i] = i;
        }

        Array.Sort(_pages, _places);
    }

    /// <summary>Gets what a mark that numbers no page gave them.</summary>
    public static PageNumbers None { get; } = new([], new PdfBatesRange(PdfBatesNumber.First, 0, string.Empty, 1, string.Empty));

    /// <summary>Gets the pages numbered: the number of each one's object, ascending.</summary>
    public ReadOnlySpan<int> Pages => _pages;

    /// <summary>Gives the text of the number of the page whose object <paramref name="page"/> numbers, one of <see cref="Pages"/>.</summary>
    public string TextOf(int page) => _range.TextOf(PdfBatesNumber.Create(NumberAt(Array.BinarySearch(_pages, page))));

    /// <summary>
    /// Gives the page label that reads as the number of the page whose object <paramref name="page"/> numbers does; false where it was given
    /// none.
    /// </summary>
    /// <remarks>
    /// A label's number has no zero before it: they are in its prefix, which another range writes where the number gains a digit. Nor does a label
    /// have a text after its number: with a suffix it is all prefix, and so is one whose number is past the integers PDF/A allows.
    /// </remarks>
    public bool TryGetLabel(int page, out PageLabel label)
    {
        var at = Array.BinarySearch(_pages, page);

        if (at < 0)
        {
            label = default;
            return false;
        }

        var number = NumberAt(at);

        if (_range.Suffix.Length > 0 || number > int.MaxValue)
        {
            label = new PageLabel(PdfPageLabelStyle.None, _range.TextOf(PdfBatesNumber.Create(number)), 1);
            return true;
        }

        if (DigitsOf(number) is var digits && digits != _padded)
        {
            (_padded, _prefix) = (digits, _range.Prefix + new string('0', Math.Max(_range.Digits - digits, 0)));
        }

        label = new PageLabel(PdfPageLabelStyle.Decimal, _prefix, number);
        return true;
    }

    /// <summary>Gives how many digits <paramref name="number"/>, 1 or more, has.</summary>
    public static int DigitsOf(long number) => number.ToString(CultureInfo.InvariantCulture).Length;

    private long NumberAt(int at) => _range.First.Value + _places[at];
}
