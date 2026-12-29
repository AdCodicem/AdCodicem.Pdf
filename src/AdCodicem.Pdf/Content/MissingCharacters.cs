using System.Globalization;
using System.Text;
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
