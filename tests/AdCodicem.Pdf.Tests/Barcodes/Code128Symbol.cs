using System.Text;
using AdCodicem.Pdf.Barcodes;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>Reads the bars of a Code 128 back, by the standard's rules and not by the encoder's code.</summary>
internal static class Code128Symbol
{
    /// <summary>Gives the values of the symbol characters, start, check and stop included, after having checked the bars and the check character.</summary>
    public static int[] Values(LinearPattern pattern)
    {
        var elements = pattern.Elements.ToArray();
        (elements.Length % 6).Should().Be(1, "every character has six elements, and the stop character seven");
        var characters = elements.Take(elements.Length - 1).Chunk(6).Select(chunk => string.Concat(chunk)).ToArray();
        var values = characters.Select(widths => Array.IndexOf(Table, widths)).ToArray();

        values.Should().NotContain(-1);
        elements[^1].Should().Be(2);
        values[^1].Should().Be(106);
        values[0].Should().BeInRange(103, 105);
        ((values[0] + values[1..^2].Select((value, index) => value * (index + 1)).Sum()) % 103).Should().Be(values[^2], "the check character is the weighted sum's");
        return values;
    }

    /// <summary>Gives the text the symbol holds, FNC1 as a group separator.</summary>
    public static string Text(LinearPattern pattern)
    {
        var values = Values(pattern);
        var text = new StringBuilder();
        var set = values[0] - 103;
        var shifted = false;

        foreach (var value in values[1..^2])
        {
            var current = shifted ? 1 - set : set;
            shifted = false;

            switch (value)
            {
                case 102:
                    text.Append('\x1D');
                    break;
                case 98 when set != 2:
                    shifted = true;
                    break;
                case 99 when set != 2:
                    set = 2;
                    break;
                case 100 when set != 1:
                    set = 1;
                    break;
                case 101 when set != 0:
                    set = 0;
                    break;
                case < 100 when set == 2:
                    text.Append(value / 10).Append(value % 10);
                    break;
                case < 96:
                    text.Append((char)(current == 0 && value >= 64 ? value - 64 : value + 32));
                    break;
                default:
                    throw new InvalidOperationException($"The value {value} has no meaning in set {set}.");
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// The fewest symbol characters a text takes, start, check and stop included, by trying every sequence of code sets: what the encoder is
    /// held to, for texts short enough.
    /// </summary>
    public static int Fewest(string text)
    {
        return 3 + Enumerable.Range(0, 3).Min(set => Rest(0, set, mayChange: true));

        int Rest(int place, int set, bool mayChange)
        {
            if (place == text.Length)
            {
                return 0;
            }

            if (text[place] == '\x80')
            {
                return Math.Min(1 + Rest(place + 1, set, mayChange: true), mayChange ? Enumerable.Range(0, 3).Min(other => 2 + Rest(place + 1, other, mayChange: false)) : 10_000);
            }

            var least = 10_000;

            if (set == 2)
            {
                if (place + 1 < text.Length && char.IsAsciiDigit(text[place]) && char.IsAsciiDigit(text[place + 1]))
                {
                    least = 1 + Rest(place + 2, 2, mayChange: true);
                }
            }
            else
            {
                least = (Has(set, text[place]) ? 1 : 2) + Rest(place + 1, set, mayChange: true);
            }

            for (var other = 0; mayChange && other < 3; other++)
            {
                least = other == set ? least : Math.Min(least, 1 + Rest(place, other, mayChange: false));
            }

            return least;
        }

        static bool Has(int set, char character) => set == 0 ? character < 96 : character >= 32;
    }

    /// <summary>The widths of each value's bars and spaces, the stop character's seventh left out, by the 11 modules public tables print.</summary>
    private static readonly string[] Table = [.. Enumerable.Range(0, 107).Select(value => Widths(value))];

    private static string Widths(int value)
    {
        // The patterns as Code 128's public tables give them, a hexadecimal number of 11 modules, a bar at one.
        ReadOnlySpan<ushort> modules =
        [
            0x6CC, 0x66C, 0x666, 0x498, 0x48C, 0x44C, 0x4C8, 0x4C4, 0x464, 0x648, 0x644, 0x624, 0x59C, 0x4DC, 0x4CE, 0x5CC,
            0x4EC, 0x4E6, 0x672, 0x65C, 0x64E, 0x6E4, 0x674, 0x76E, 0x74C, 0x72C, 0x726, 0x764, 0x734, 0x732, 0x6D8, 0x6C6,
            0x636, 0x518, 0x458, 0x446, 0x588, 0x468, 0x462, 0x688, 0x628, 0x622, 0x5B8, 0x58E, 0x46E, 0x5D8, 0x5C6, 0x476,
            0x776, 0x68E, 0x62E, 0x6E8, 0x6E2, 0x6EE, 0x758, 0x746, 0x716, 0x768, 0x762, 0x71A, 0x77A, 0x642, 0x78A, 0x530,
            0x50C, 0x4B0, 0x486, 0x42C, 0x426, 0x590, 0x584, 0x4D0, 0x4C2, 0x434, 0x432, 0x612, 0x650, 0x7BA, 0x614, 0x47A,
            0x53C, 0x4BC, 0x49E, 0x5E4, 0x4F4, 0x4F2, 0x7A4, 0x794, 0x792, 0x6DE, 0x6F6, 0x7B6, 0x578, 0x51E, 0x45E, 0x5E8,
            0x5E2, 0x7A8, 0x7A2, 0x5DE, 0x5EE, 0x75E, 0x7AE, 0x684, 0x690, 0x69C, 0x63A,
        ];
        var bits = Convert.ToString(modules[value], 2);
        var widths = new StringBuilder();

        for (int start = 0, end; start < bits.Length; start = end)
        {
            for (end = start; end < bits.Length && bits[end] == bits[start]; end++)
            {
            }

            widths.Append(end - start);
        }

        return widths.ToString();
    }
}
