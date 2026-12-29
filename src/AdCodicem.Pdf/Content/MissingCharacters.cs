using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Content;

/// <summary>The code points a font was asked for and lacks, with how many times each was.</summary>
internal sealed class MissingCharacters
{
    /// <summary>The most code points a message lists.</summary>
    internal const int Listed = 64;

    private readonly Dictionary<int, int> _counts = new(SeededComparer.Instance);

    /// <summary>Gets how many code points there are.</summary>
    public int Count => _counts.Count;

    /// <summary>Counts the code points of <paramref name="characters"/>; half of a pair, alone, counts as itself, and one that shows nothing is not missed.</summary>
    public void Add(ReadOnlySpan<char> characters)
    {
        while (!characters.IsEmpty)
        {
            var valid = Rune.DecodeFromUtf16(characters, out var rune, out var length) == System.Buffers.OperationStatus.Done;
            var codePoint = valid ? rune.Value : characters[0];

            if (!UnicodeText.IsIgnorable(codePoint))
            {
                _counts[codePoint] = _counts.GetValueOrDefault(codePoint) + 1;
            }

            characters = characters[length..];
        }
    }

    /// <summary>Counts the code points of <paramref name="characters"/>, seen as one, that a font lacks; all of them where it has each, but not together.</summary>
    public void AddLacking(ReadOnlySpan<char> characters, PdfFontCoverage coverage)
    {
        if (!TryAddLacking(characters, coverage, static (coverage, codePoint) => coverage.Covers(codePoint)))
        {
            Add(characters);
        }
    }

    /// <summary>Counts the code points of <paramref name="characters"/> that show something and that <paramref name="has"/> says are lacking; false for none.</summary>
    /// <param name="characters">The characters.</param>
    /// <param name="fonts">What <paramref name="has"/> is given, which then captures nothing.</param>
    /// <param name="has">Tells whether it has a code point.</param>
    public bool TryAddLacking<T>(ReadOnlySpan<char> characters, T fonts, Func<T, int, bool> has)
    {
        var isLacking = false;

        for (var at = 0; at < characters.Length;)
        {
            var codePoint = UnicodeText.CodePointAt(characters, at, out var length);

            if (!UnicodeText.IsIgnorable(codePoint) && !has(fonts, codePoint))
            {
                Add(characters.Slice(at, length));
                isLacking = true;
            }

            at += length;
        }

        return isLacking;
    }

    /// <summary>Lists the code points in their order, each with its count where it is more than one, up to <see cref="Listed"/>.</summary>
    public override string ToString()
    {
        var builder = new StringBuilder();

        foreach (var (codePoint, count) in _counts.OrderBy(static entry => entry.Key).Take(Listed))
        {
            builder.Append(builder.Length == 0 ? "" : ", ").Append(CultureInfo.InvariantCulture, $"U+{codePoint:X4}");

            if (count > 1)
            {
                builder.Append(CultureInfo.InvariantCulture, $" ({count} times)");
            }
        }

        return Count > Listed ? builder.Append(CultureInfo.InvariantCulture, $" and {Count - Listed} more").ToString() : builder.ToString();
    }
}
