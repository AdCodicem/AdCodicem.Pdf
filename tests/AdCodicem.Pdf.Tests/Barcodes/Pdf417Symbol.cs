using System.Numerics;
using AdCodicem.Pdf.Barcodes;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>Reads the modules of a PDF417 back, as ISO/IEC 15438 has a decoder do it: no image, no detection, no correction.</summary>
/// <remarks>Written from the standard's text, apart from the encoder: what they share is the table of the characters, which decoders read back.</remarks>
internal sealed class Pdf417Symbol
{
    private const int Prime = 929;
    private const string Mixed = "0123456789&\r\t,:#-.$/+%*=^";
    private const string Punctuation = ";<>@[\\]_`~!\r\t,:\n-.$/\"|*()?{}'";

    private static readonly Dictionary<uint, int>[] Characters =
        [.. Enumerable.Range(0, 3).Select(row => Enumerable.Range(0, Prime).ToDictionary(value => Pdf417Patterns.Of(row, value)))];

    /// <summary>Reads a code, and refuses one whose start, stop, indicators, length or correction is not what the standard asks.</summary>
    public Pdf417Symbol(Pdf417 code)
    {
        var modules = code.Modules;
        var across = (modules.Columns - 1) / 17;
        var columns = across - (code.IsCompact ? 2 : 4);
        var levels = new HashSet<int>();
        var all = new List<int>();

        for (var row = 0; row < modules.Rows; row++)
        {
            Bits(modules, row, 0, 17).Should().Be("11111111010101000");
            var left = Character(modules, row, 1);
            all.AddRange(Enumerable.Range(2, columns).Select(column => Character(modules, row, column)));
            Fact(left, row, row % 3);

            if (code.IsCompact)
            {
                Bits(modules, row, modules.Columns - 1, 1).Should().Be("1");
            }
            else
            {
                Fact(Character(modules, row, columns + 2), row, (row + 2) % 3);
                Bits(modules, row, modules.Columns - 18, 18).Should().Be("111111101000101001");
            }
        }

        Level = levels.Should().ContainSingle().Subject;
        Rows = modules.Rows;
        Columns = columns;
        all[0].Should().Be(all.Count - (2 << Level), "the first codeword says how many there are before the correction");

        // Every codeword is a coefficient of a polynomial that the first powers of 3 are roots of.
        for (int power = 1, root = 3; power <= 2 << Level; power++, root = root * 3 % Prime)
        {
            all.Aggregate(0, (sum, codeword) => ((sum * root) + codeword) % Prime).Should().Be(0);
        }

        Correction = [.. all.Skip(all[0])];
        Data = [.. all.Take(all[0]).Skip(1)];

        void Fact(int indicator, int row, int fact)
        {
            (indicator / 30).Should().Be(row / 3);

            switch (fact)
            {
                case 0: (indicator % 30).Should().Be((modules.Rows - 1) / 3); break;
                case 1:
                    (indicator % 30 % 3).Should().Be((modules.Rows - 1) % 3);
                    levels.Add(indicator % 30 / 3);
                    break;
                default: (indicator % 30).Should().Be(columns - 1); break;
            }
        }
    }

    public int Rows { get; }

    public int Columns { get; }

    public int Level { get; }

    /// <summary>The codewords after the first, their padding included.</summary>
    public int[] Data { get; }

    public int[] Correction { get; }

    /// <summary>The codewords without those that end them and say nothing.</summary>
    public int[] Said => [.. Data.Take(Data.Length - Data.Reverse().TakeWhile(codeword => codeword == 900).Count())];

    /// <summary>The interpretation the content declares before anything else, once <see cref="Content"/> has read it; null for none.</summary>
    public int? Interpretation { get; private set; }

    /// <summary>Decodes the content.</summary>
    public byte[] Content()
    {
        var bytes = new List<byte>();
        var place = 0;
        var mode = 900;

        if (Data[0] == 927)
        {
            Interpretation = Data[1];
            place = 2;
        }

        while (place < Data.Length)
        {
            if (Data[place] is 900 or 901 or 902 or 924)
            {
                mode = Data[place++];
            }

            var end = place;

            while (end < Data.Length && (Data[end] < 900 || Data[end] == 913))
            {
                // What follows a shift is a byte, whatever its value.
                end += Data[end] == 913 ? 2 : 1;
            }

            var part = Data[place..end];

            switch (mode)
            {
                case 900: ReadText(part, bytes); break;
                case 902: ReadDigits(part, bytes); break;
                default: ReadBytes(part, mode == 924, bytes); break;
            }

            place = end;
        }

        return [.. bytes];
    }

    /// <summary>
    /// Finds the fewest codewords for a content by trying every way: each text value, shift and latch the standard has, from the start on, the least
    /// first. For short contents alone.
    /// </summary>
    public static int Fewest(byte[] content)
    {
        // A mode: 0 to 3 a sub-mode of text; 4 bytes, by how many so far; 5 digits, by how many so far. Half: whether half of a codeword is left.
        var queue = new PriorityQueue<(int Place, int Mode, int Count, bool Half), int>();
        var seen = new HashSet<(int, int, int, bool)>();
        queue.Enqueue((0, 0, 0, false), 0);

        while (queue.TryDequeue(out var at, out var cost))
        {
            if (!seen.Add(at))
            {
                continue;
            }

            if (at.Place == content.Length)
            {
                return cost;
            }

            var (place, mode, count, half) = at;
            var value = content[place];

            if (mode <= 3)
            {
                var one = cost + (half ? 0 : 1);

                if (Values(mode).Contains((char)value))
                {
                    queue.Enqueue((place + 1, mode, 0, !half), one);
                }

                if ((mode != 3 && Values(3).Contains((char)value)) || (mode == 1 && Values(0).Contains((char)value)))
                {
                    queue.Enqueue((place + 1, mode, 0, half), cost + 1);
                }

                foreach (var to in (int[])(mode switch { 0 => [1, 2], 1 => [2], 2 => [0, 1, 3], _ => [0] }))
                {
                    queue.Enqueue((place, to, 0, !half), one);
                }

                queue.Enqueue((place + 1, mode == 3 && half ? 0 : mode, 0, false), cost + 2);
            }
            else
            {
                queue.Enqueue((place, 0, 0, false), cost + 1);
            }

            if (mode == 4)
            {
                queue.Enqueue((place + 1, 4, (count + 1) % 6, false), cost + (count == 5 ? 0 : 1));
            }

            if (mode == 5 && char.IsAsciiDigit((char)value))
            {
                queue.Enqueue((place + 1, 5, (count + 1) % 44, false), cost + (count == 0 || (count < 43 && (count + 1) % 3 == 0) ? 1 : 0));
            }

            if (mode != 4)
            {
                queue.Enqueue((place, 4, 0, false), cost + 1);
            }

            if (mode != 5)
            {
                queue.Enqueue((place, 5, 0, false), cost + 1);
            }
        }

        throw new InvalidOperationException("Every content is some bytes.");
    }

    private static string Values(int subMode) => subMode switch
    {
        0 => "ABCDEFGHIJKLMNOPQRSTUVWXYZ ",
        1 => "abcdefghijklmnopqrstuvwxyz ",
        2 => Mixed + "\u0100 ",
        _ => Punctuation,
    };

    private static void ReadText(int[] codewords, List<byte> bytes)
    {
        var values = new List<int>();
        var (latched, shifted) = (0, -1);

        for (var index = 0; index < codewords.Length; index++)
        {
            if (codewords[index] == 913)
            {
                // A shift just before is no more than what filled a codeword.
                shifted = -1;
                bytes.Add((byte)codewords[++index]);
                continue;
            }

            foreach (var value in new[] { codewords[index] / 30, codewords[index] % 30 })
            {
                var subMode = shifted >= 0 ? shifted : latched;
                shifted = -1;

                switch (subMode, value)
                {
                    case (0, 27) or (2, 27): latched = 1; break;
                    case (0, 28) or (1, 28): latched = 2; break;
                    case (2, 28) or (3, 29): latched = 0; break;
                    case (2, 25): latched = 3; break;
                    case (1, 27): shifted = 0; break;
                    case (_, 29): shifted = 3; break;
                    default: bytes.Add((byte)Values(subMode)[value]); break;
                }
            }
        }
    }

    private static void ReadBytes(int[] codewords, bool isWhole, List<byte> bytes)
    {
        if (isWhole)
        {
            (codewords.Length % 5).Should().Be(0);
        }

        // After 901 the last group is no six bytes: five codewords that end it are five bytes.
        var groups = isWhole ? codewords.Length / 5 : (codewords.Length - 1) / 5;

        for (var group = 0; group < groups; group++)
        {
            var number = codewords.Skip(group * 5).Take(5).Aggregate(0L, (sum, codeword) => (sum * 900) + codeword);
            bytes.AddRange(Enumerable.Range(0, 6).Select(index => (byte)(number >> (40 - (8 * index)))));
        }

        bytes.AddRange(codewords.Skip(groups * 5).Select(codeword => (byte)codeword));
    }

    private static void ReadDigits(int[] codewords, List<byte> bytes)
    {
        foreach (var group in codewords.Chunk(15))
        {
            var text = group.Aggregate(BigInteger.Zero, (sum, codeword) => (sum * 900) + codeword).ToString(System.Globalization.CultureInfo.InvariantCulture);
            text[0].Should().Be('1');
            bytes.AddRange(text[1..].Select(digit => (byte)digit));
        }
    }

    private static int Character(ModuleMatrix modules, int row, int column) =>
        Characters[row % 3][(uint)Enumerable.Range(0, 17).Sum(module => modules.IsDark(row, (column * 17) + module) ? 1 << module : 0)];

    private static string Bits(ModuleMatrix modules, int row, int start, int count) =>
        string.Concat(Enumerable.Range(start, count).Select(column => modules.IsDark(row, column) ? '1' : '0'));
}
