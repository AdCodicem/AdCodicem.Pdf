using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Barcodes;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>What the modules of a QR Code say, read from them alone: no image, no detection, and nothing of the encoder.</summary>
/// <param name="Version">Its version, by its size.</param>
/// <param name="Level">Its level: 0 for L to 3 for H.</param>
/// <param name="Mask">Its mask.</param>
/// <param name="DeclaresUtf8">Whether an ECI says that its bytes are in UTF-8.</param>
/// <param name="IsGs1">Whether FNC1 in the first position says that it is GS1 data.</param>
/// <param name="Segments">Its segments: the mode, 0 numeric, 1 alphanumeric and 2 bytes, and how many characters each has.</param>
/// <param name="Bits">How many bits its segments take, headers included and ECI and FNC1 left out.</param>
/// <param name="Content">Its content, in bytes.</param>
/// <param name="Codewords">Its codewords in the order they are placed, data and correction.</param>
internal sealed record QrCodeReader(
    int Version, int Level, int Mask, bool DeclaresUtf8, bool IsGs1, IReadOnlyList<(int Mode, int Length)> Segments, int Bits, byte[] Content, byte[] Codewords)
{
    private const string Alphanumerics = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";

    /// <summary>Reads a code, and throws where anything in it is not as the standard has it, its patterns and the padding included.</summary>
    public static QrCodeReader Read(ModuleMatrix modules)
    {
        var size = modules.Rows;
        Check(modules.Columns == size && size % 4 == 1, "its size");
        var version = (size - 17) / 4;
        var patterns = Patterns(version);

        for (var place = 0; place < size * size; place++)
        {
            var (row, column) = Math.DivRem(place, size);
            Check(patterns[row, column] is not { } dark || dark == modules.IsDark(row, column), $"its pattern at {row}, {column}");
        }

        CheckVersion(modules, version);
        var (level, mask) = Format(modules);
        var codewords = Unmasked(modules, patterns, mask);
        var data = Data(codewords, version, level);
        var bits = string.Concat(data.Select(codeword => codeword.ToString("B8", CultureInfo.InvariantCulture)));
        return Segmented(bits, new(version, level, mask, false, false, [], 0, [], codewords));
    }

    private static QrCodeReader Segmented(string bits, QrCodeReader read)
    {
        var (place, start) = (0, 0);
        var segments = new List<(int, int)>();
        var content = new List<byte>();

        int Take(int count)
        {
            place += count;
            return Convert.ToInt32(bits[(place - count)..place], 2);
        }

        if (bits.StartsWith("0111", StringComparison.Ordinal))
        {
            place = 4;
            Check(Take(8) == 26, "its ECI");
            read = read with { DeclaresUtf8 = true };
            start = place;
        }

        if (bits.StartsWith("0101", StringComparison.Ordinal))
        {
            read = read with { IsGs1 = true };
            start = place = 4;
        }

        while (bits.Length - place >= 4 && Take(4) is not 0 and var indicator)
        {
            var mode = indicator switch { 1 => 0, 2 => 1, 4 => 2, _ => throw new InvalidOperationException($"The mode {indicator} is none we write.") };
            var range = read.Version < 10 ? 0 : read.Version < 27 ? 1 : 2;
            var length = Take(new[,] { { 10, 12, 14 }, { 9, 11, 13 }, { 8, 16, 16 } }[mode, range]);
            segments.Add((mode, length));
            var first = content.Count;

            for (var left = length; left > 0;)
            {
                var group = int.Min(left, mode == 0 ? 3 : mode == 1 ? 2 : 1);
                left -= group;

                switch (mode)
                {
                    case 0:
                        content.AddRange(Encoding.ASCII.GetBytes(Take((group * 3) + 1).ToString($"D{group}", CultureInfo.InvariantCulture)));
                        break;
                    case 1 when group == 2:
                        var (leading, trailing) = Math.DivRem(Take(11), 45);
                        content.AddRange([(byte)Alphanumerics[leading], (byte)Alphanumerics[trailing]]);
                        break;
                    case 1:
                        content.Add((byte)Alphanumerics[Take(6)]);
                        break;
                    default:
                        content.Add((byte)Take(8));
                        break;
                }
            }

            if (read.IsGs1 && mode == 1)
            {
                // A percent sign is a separator, and two are one percent sign.
                var characters = Encoding.ASCII.GetString([.. content[first..]]).Replace("%%", "\0", StringComparison.Ordinal).Replace('%', '\x1D').Replace('\0', '%');
                content.RemoveRange(first, content.Count - first);
                content.AddRange(Encoding.ASCII.GetBytes(characters));
            }

            read = read with { Bits = place - start };
        }

        // The terminator, zeros to the codeword's end, then 236 and 17 in turn.
        var end = int.Min(start + read.Bits + 4, bits.Length);
        var padded = (end + 7) / 8 * 8;
        Check(!bits[(start + read.Bits)..padded].Contains('1', StringComparison.Ordinal), "its terminator");

        for (var codeword = padded; codeword < bits.Length; codeword += 8)
        {
            Check(bits[codeword..(codeword + 8)] == ((codeword - padded) % 16 == 0 ? "11101100" : "00010001"), "its padding");
        }

        return read with { Segments = segments, Content = [.. content] };
    }

    /// <summary>Gives the modules every code of a version has; null where they say something.</summary>
    public static bool?[,] Patterns(int version)
    {
        var size = 17 + (4 * version);
        var patterns = new bool?[size, size];

        for (var place = 0; place < size; place++)
        {
            patterns[6, place] = patterns[place, 6] = place % 2 == 0;
        }

        foreach (var row in QrCodeTables.AlignmentsOf(version))
        {
            foreach (var column in QrCodeTables.AlignmentsOf(version))
            {
                if (!((row < 8 && (column < 8 || column > size - 9)) || (row > size - 9 && column < 8)))
                {
                    Draw(row - 2, column - 2, "#####", "#...#", "#.#.#", "#...#", "#####");
                }
            }
        }

        string[] finder = ["         ", " ####### ", " #.....# ", " #.###.# ", " #.###.# ", " #.###.# ", " #.....# ", " ####### ", "         "];
        Draw(-1, -1, finder);
        Draw(-1, size - 8, finder);
        Draw(size - 8, -1, finder);
        patterns[size - 8, 8] = true;
        return patterns;

        void Draw(int top, int left, params string[] rows)
        {
            for (var place = 0; place < rows.Length * rows[0].Length; place++)
            {
                var (row, column) = Math.DivRem(place, rows[0].Length);

                if (top + row >= 0 && top + row < size && left + column >= 0 && left + column < size)
                {
                    patterns[top + row, left + column] = rows[row][column] == '#';
                }
            }
        }
    }

    private static void CheckVersion(ModuleMatrix modules, int version)
    {
        if (version >= 7)
        {
            var (below, beside) = (0, 0);

            for (var bit = 17; bit >= 0; bit--)
            {
                below = (below << 1) | (modules.IsDark(modules.Rows - 11 + (bit % 3), bit / 3) ? 1 : 0);
                beside = (beside << 1) | (modules.IsDark(bit / 3, modules.Rows - 11 + (bit % 3)) ? 1 : 0);
            }

            Check(below == beside && below >> 12 == version && Divides(below, 0b1111100100101, 12), "what it says of its version");
        }
    }

    /// <summary>Gives where the two copies of the format are, its first bit first.</summary>
    public static (int Row, int Column)[][] FormatPlaces(int size) =>
    [
        [.. Enumerable.Range(0, 6).Select(column => (8, column)), (8, 7), (8, 8), (7, 8), .. Enumerable.Range(0, 6).Select(row => (5 - row, 8))],
        [.. Enumerable.Range(0, 7).Select(row => (size - 1 - row, 8)), .. Enumerable.Range(0, 8).Select(column => (8, size - 8 + column))],
    ];

    private static (int Level, int Mask) Format(ModuleMatrix modules)
    {
        var places = FormatPlaces(modules.Rows);
        var (one, other) = (Bits(places[0]), Bits(places[1]));
        Check(one == other, "one of its two formats");
        var format = one ^ 0b101010000010010;
        Check(Divides(format, 0b10100110111, 10), "its format");
        return ((format >> 13) switch { 1 => 0, 0 => 1, 3 => 2, _ => 3 }, format >> 10 & 7);

        int Bits((int Row, int Column)[] places) => places.Aggregate(0, (value, place) => (value << 1) | (modules.IsDark(place.Row, place.Column) ? 1 : 0));
    }

    private static bool Divides(int value, int divisor, int degree)
    {
        for (var bit = 20; bit >= degree; bit--)
        {
            value ^= (value >> bit & 1) != 0 ? divisor << (bit - degree) : 0;
        }

        return value == 0;
    }

    private static byte[] Unmasked(ModuleMatrix modules, bool?[,] patterns, int mask)
    {
        var size = modules.Rows;
        var bits = new StringBuilder();
        var up = true;

        foreach (var right in Enumerable.Range(0, size / 2).Select(pair => size - 1 - (2 * pair)).Select(column => column <= 6 ? column - 1 : column))
        {
            foreach (var row in up ? Enumerable.Range(0, size).Reverse() : Enumerable.Range(0, size))
            {
                foreach (var column in new[] { right, right - 1 })
                {
                    if (IsData(patterns, row, column))
                    {
                        bits.Append(modules.IsDark(row, column) ^ Changes(mask, row, column) ? '1' : '0');
                    }
                }
            }

            up = !up;
        }

        var left = bits.Length % 8;
        Check(left == 0 || !bits.ToString(bits.Length - left, left).Contains('1', StringComparison.Ordinal), "the modules left over");
        return [.. Enumerable.Range(0, bits.Length / 8).Select(place => Convert.ToByte(bits.ToString(8 * place, 8), 2))];
    }

    /// <summary>Says whether a module is one of the content or of its correction.</summary>
    public static bool IsData(bool?[,] patterns, int row, int column)
    {
        var size = patterns.GetLength(0);
        return patterns[row, column] is null
            && !((row == 8 && (column < 9 || column >= size - 8)) || (column == 8 && (row < 9 || row >= size - 8)))
            && !(size >= 45 && ((row < 6 && column >= size - 11) || (column < 6 && row >= size - 11)));
    }

    /// <summary>Says whether a mask changes a module of the content.</summary>
    public static bool Changes(int mask, int i, int j) => mask switch
    {
        0 => (i + j) % 2 == 0,
        1 => i % 2 == 0,
        2 => j % 3 == 0,
        3 => (i + j) % 3 == 0,
        4 => ((i / 2) + (j / 3)) % 2 == 0,
        5 => (i * j % 2) + (i * j % 3) == 0,
        6 => ((i * j % 2) + (i * j % 3)) % 2 == 0,
        _ => (((i + j) % 2) + (i * j % 3)) % 2 == 0,
    };

    /// <summary>Puts the blocks back in order, once each is shown to be a word of the code: its polynomial is 0 at every root.</summary>
    private static byte[] Data(byte[] codewords, int version, int level)
    {
        var (lengths, correction) = QrCodeTables.BlocksOf(version, level);
        Check(codewords.Length == lengths.Sum() + (lengths.Length * correction), "how many codewords it has");
        var blocks = lengths.Select(_ => new List<byte>()).ToArray();
        var place = 0;

        for (var index = 0; index < lengths.Max(); index++)
        {
            foreach (var (block, _) in blocks.Zip(lengths).Where(block => index < block.Second))
            {
                block.Add(codewords[place++]);
            }
        }

        for (; place < codewords.Length; place++)
        {
            blocks[(place - lengths.Sum()) % blocks.Length].Add(codewords[place]);
        }

        for (var (root, power) = (1, 0); power < correction; root = Times(root, 2), power++)
        {
            Check(blocks.All(block => block.Aggregate(0, (value, codeword) => Times(value, root) ^ codeword) == 0), "its correction");
        }

        return [.. blocks.Zip(lengths).SelectMany(block => block.First.Take(block.Second))];
    }

    /// <summary>Multiplies two elements of the field without a table.</summary>
    private static int Times(int left, int right)
    {
        var product = 0;

        for (; right != 0; right >>= 1)
        {
            product ^= (right & 1) != 0 ? left : 0;
            left = (left << 1) ^ (left >= 128 ? 0b100011101 : 0);
        }

        return product;
    }

    private static void Check(bool holds, string what)
    {
        if (!holds)
        {
            throw new InvalidOperationException($"The code is wrong in {what}.");
        }
    }
}
