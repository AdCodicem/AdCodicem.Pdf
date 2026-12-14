using System.Runtime.InteropServices;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Compresses page labels, given page by page in order, into the fewest ranges that give them (M06, *Page labels*), and
/// writes ranges as a <c>/PageLabels</c> number tree.
/// </summary>
/// <remarks>
/// <para>
/// A page starts a range unless it continues the page before it — the same style and prefix, and the next number where the
/// style writes one (<see cref="PageLabel.Continues"/>): since a range's labels follow from its first, a page that continues
/// the one before it can always share its range, and one that does not never can, so the ranges are the fewest. The first
/// page starts one, so the tree written always has a key 0, as ISO 32000-1 (12.4.2) requires. A sequence no range can
/// express, numbers running down after a reorder, costs a range a page. Memory follows the ranges, not the pages.
/// </para>
/// <para>
/// Prefixes are compared by instance: each new string given is taken to the first equal one given before, its text hashed
/// once, so that a page's label is compared with the one before it in constant time, however long its prefix — a prefix
/// compared by its characters at each page would make pages times characters. In the tree written, a prefix longer than
/// <see cref="SharedPrefixLength"/> that several ranges give is written once, as an object of its own.
/// </para>
/// </remarks>
internal sealed class PageLabelBuilder
{
    /// <summary>A label's style.</summary>
    internal static readonly PdfName S = PdfName.Get("S");

    /// <summary>A label's prefix.</summary>
    internal static readonly PdfName P = PdfName.Get("P");

    /// <summary>A range's first number.</summary>
    internal static readonly PdfName St = PdfName.Get("St");

    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName UpperR = PdfName.Get("R");
    private static readonly PdfName LowerR = PdfName.Get("r");
    private static readonly PdfName UpperA = PdfName.Get("A");
    private static readonly PdfName LowerA = PdfName.Get("a");

    /// <summary>The most characters a prefix written in each range that gives it has: a longer one several give is shared.</summary>
    internal const int SharedPrefixLength = 64;

    private readonly List<PdfPageLabelRange> _ranges = [];
    private readonly Dictionary<string, string> _byInstance = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, string> _byText = new(StringComparer.Ordinal);
    private PageLabel _last;

    /// <summary>Gets how many pages were given.</summary>
    public int Count { get; private set; }

    /// <summary>Gives the label of the next page.</summary>
    public void Add(PageLabel label)
    {
        label = label with { Prefix = Canonical(label.Prefix) };

        // The same as PageLabel.Continues, the prefixes compared by instance now that equal ones share one.
        var continues = Count > 0
            && label.Style == _last.Style
            && ReferenceEquals(label.Prefix, _last.Prefix)
            && (label.Style == PdfPageLabelStyle.None || (_last.Number < long.MaxValue && label.Number == _last.Number + 1));

        if (!continues)
        {
            _ranges.Add(PdfPageLabelRange.Unchecked((PdfPageIndex)Count, label.Style, label.Prefix, label.Style == PdfPageLabelStyle.None ? 1 : label.Number));
        }

        _last = label;
        Count++;
    }

    /// <summary>Gives the ranges of the pages given.</summary>
    public PdfPageLabels ToLabels() => new([.. _ranges], PdfReaderLimits.Default.MaxPageLabelLength);

    /// <summary>
    /// Builds the number tree of <paramref name="ranges"/>: each range a dictionary under its first page's index, its
    /// <c>/S</c>, its <c>/P</c> where it has a prefix, re-encoded as a text string, and its <c>/St</c> where it numbers from
    /// past 1.
    /// </summary>
    /// <param name="ranges">The ranges, in the order of their first pages.</param>
    /// <param name="sink">What places each node of the tree but the root, and each prefix written once for several ranges.</param>
    /// <returns>The tree's root.</returns>
    public static PdfDictionary Tree(IReadOnlyList<PdfPageLabelRange> ranges, NumberTree.ISink sink)
    {
        var entries = new NumberTree.Entry[ranges.Count];

        // How many ranges give each long prefix, by instance, then the object of each that more than one gives.
        var uses = new Dictionary<string, int>(ReferenceEqualityComparer.Instance);
        var placed = new Dictionary<string, PdfReference>(ReferenceEqualityComparer.Instance);

        foreach (var range in ranges)
        {
            if (range.Prefix.Length > SharedPrefixLength)
            {
                CollectionsMarshal.GetValueRefOrAddDefault(uses, range.Prefix, out _)++;
            }
        }

        for (var at = 0; at < entries.Length; at++)
        {
            var range = ranges[at];
            var value = new PdfDictionary(3);

            if (Name(range.Style) is { } style)
            {
                value.Set(S, style);
            }

            if (range.Prefix.Length > SharedPrefixLength && uses[range.Prefix] > 1)
            {
                if (!placed.TryGetValue(range.Prefix, out var prefix))
                {
                    prefix = sink.Add(PdfString.FromText(range.Prefix));
                    placed.Add(range.Prefix, prefix);
                }

                value.Set(P, prefix);
            }
            else if (range.Prefix.Length > 0)
            {
                value.Set(P, PdfString.FromText(range.Prefix));
            }

            if (range.Style != PdfPageLabelStyle.None && range.FirstNumber != 1)
            {
                value.Set(St, PdfInteger.Create(range.FirstNumber));
            }

            entries[at] = new NumberTree.Entry((int)range.StartIndex, value);
        }

        return NumberTree.Build(entries, sink);
    }

    /// <summary>Gives the instance of <paramref name="prefix"/> that this builder holds: the first equal one it was given.</summary>
    private string Canonical(string prefix)
    {
        if (prefix.Length == 0)
        {
            return string.Empty;
        }

        if (!_byInstance.TryGetValue(prefix, out var canonical))
        {
            if (!_byText.TryGetValue(prefix, out canonical))
            {
                canonical = prefix;
                _byText.Add(prefix, prefix);
            }

            _byInstance.Add(prefix, canonical);
        }

        return canonical;
    }

    /// <summary>Gives the style a label's <c>/S</c> names: none for a name the specification does not list, or for no name.</summary>
    internal static PdfPageLabelStyle StyleOf(PdfName? name) => name switch
    {
        null => PdfPageLabelStyle.None,
        _ when name == D => PdfPageLabelStyle.Decimal,
        _ when name == UpperR => PdfPageLabelStyle.UpperRoman,
        _ when name == LowerR => PdfPageLabelStyle.LowerRoman,
        _ when name == UpperA => PdfPageLabelStyle.UpperLetters,
        _ when name == LowerA => PdfPageLabelStyle.LowerLetters,
        _ => PdfPageLabelStyle.None,
    };

    private static PdfName? Name(PdfPageLabelStyle style) => style switch
    {
        PdfPageLabelStyle.Decimal => D,
        PdfPageLabelStyle.UpperRoman => UpperR,
        PdfPageLabelStyle.LowerRoman => LowerR,
        PdfPageLabelStyle.UpperLetters => UpperA,
        PdfPageLabelStyle.LowerLetters => LowerA,
        _ => null,
    };
}
