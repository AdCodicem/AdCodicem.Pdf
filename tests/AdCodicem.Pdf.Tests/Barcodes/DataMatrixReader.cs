using AdCodicem.Pdf.Barcodes;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>What the modules of a Data Matrix say, read from them alone: no image, no detection, and nothing of the encoder.</summary>
/// <param name="Content">Its content, in bytes.</param>
/// <param name="DeclaresUtf8">Whether an ECI says that its bytes are in UTF-8.</param>
/// <param name="IsGs1">Whether an FNC1 before it says that it is GS1 data; each other FNC1 is a group separator in the content.</param>
/// <param name="Encodations">The encodations it goes through, a letter each: A for ASCII, C, T, X, E and B.</param>
/// <param name="Used">How many codewords come before the pads.</param>
/// <param name="Data">How many codewords of data it has, the pads included.</param>
internal sealed record DataMatrixReader(byte[] Content, bool DeclaresUtf8, bool IsGs1, string Encodations, int Used, int Data)
{
    /// <summary>The codewords, those of correction after those of data.</summary>
    public byte[] Codewords { get; private init; } = [];

    /// <summary>The sizes: rows, columns, the regions down and across, the codewords of data, those of correction in all, and the blocks.</summary>
    /// <remarks>As the documentation of the public encoders lists them; each is confirmed by the referees' decoders.</remarks>
    public static IReadOnlyList<(int Rows, int Columns, int Down, int Across, int Data, int Correction, int Blocks)> Sizes { get; } =
    [
        (10, 10, 1, 1, 3, 5, 1), (12, 12, 1, 1, 5, 7, 1), (14, 14, 1, 1, 8, 10, 1), (16, 16, 1, 1, 12, 12, 1), (18, 18, 1, 1, 18, 14, 1),
        (20, 20, 1, 1, 22, 18, 1), (22, 22, 1, 1, 30, 20, 1), (24, 24, 1, 1, 36, 24, 1), (26, 26, 1, 1, 44, 28, 1), (32, 32, 2, 2, 62, 36, 1),
        (36, 36, 2, 2, 86, 42, 1), (40, 40, 2, 2, 114, 48, 1), (44, 44, 2, 2, 144, 56, 1), (48, 48, 2, 2, 174, 68, 1), (52, 52, 2, 2, 204, 84, 2),
        (64, 64, 4, 4, 280, 112, 2), (72, 72, 4, 4, 368, 144, 4), (80, 80, 4, 4, 456, 192, 4), (88, 88, 4, 4, 576, 224, 4), (96, 96, 4, 4, 696, 272, 4),
        (104, 104, 4, 4, 816, 336, 6), (120, 120, 6, 6, 1050, 408, 6), (132, 132, 6, 6, 1304, 496, 8), (144, 144, 6, 6, 1558, 620, 10),
        (8, 18, 1, 1, 5, 7, 1), (8, 32, 1, 2, 10, 11, 1), (12, 26, 1, 1, 16, 14, 1), (12, 36, 1, 2, 22, 18, 1), (16, 36, 1, 2, 32, 24, 1), (16, 48, 1, 2, 49, 28, 1),
    ];

    /// <summary>Reads a code, and throws where anything in it is not as the standard has it, its borders, its correction and its pads included.</summary>
    public static DataMatrixReader Read(ModuleMatrix modules)
    {
        var size = Sizes.Single(size => size.Rows == modules.Rows && size.Columns == modules.Columns);
        var (height, width) = (size.Rows / size.Down, size.Columns / size.Across);
        var inside = new List<List<bool>>();

        for (var row = 0; row < size.Rows; row++)
        {
            var line = new List<bool>();

            for (var column = 0; column < size.Columns; column++)
            {
                var (down, across, dark) = (row % height, column % width, modules.IsDark(row, column));

                if (across == 0 || down == height - 1)
                {
                    Check(dark, "its solid borders");
                }
                else if (down == 0 || across == width - 1)
                {
                    Check(dark == (down == 0 ? across % 2 == 0 : down % 2 == 1), "its broken borders");
                }
                else
                {
                    line.Add(dark);
                }
            }

            if (line.Count > 0)
            {
                inside.Add(line);
            }
        }

        var codewords = ReadCodewords([.. inside.Select(line => line.ToArray())], size.Data + size.Correction);
        CheckCorrection(codewords, size.Data, size.Blocks);
        return Decode(codewords[..size.Data]) with { Codewords = codewords };
    }

    /// <summary>Reads the codewords from where the standard's figure has each: a map of the bits is drawn first, one codeword after the other.</summary>
    private static byte[] ReadCodewords(bool[][] dark, int count)
    {
        var (rows, columns) = (dark.Length, dark[0].Length);
        var map = new int?[rows, columns];
        var next = 0;

        void Corner(params (int Row, int Column)[] places)
        {
            foreach (var (bit, place) in places.Index())
            {
                map[place.Row, place.Column] = (8 * next) + bit;
            }

            next++;
        }

        void Shape(int row, int column)
        {
            if (row < 0 || row >= rows || column < 0 || column >= columns || map[row, column] is not null)
            {
                return;
            }

            (int, int)[] places = [(-2, -2), (-2, -1), (-1, -2), (-1, -1), (-1, 0), (0, -2), (0, -1), (0, 0)];

            foreach (var (bit, (up, left)) in places.Index())
            {
                var (r, c) = (row + up, column + left);
                (r, c) = r < 0 ? (r + rows, c + 4 - ((rows + 4) % 8)) : (r, c);
                (r, c) = c < 0 ? (r + 4 - ((columns + 4) % 8), c + columns) : (r, c);
                map[r, c] = (8 * next) + bit;
            }

            next++;
        }

        // The codewords are on diagonals four apart: the k-th begins at the left or the bottom where k is even, and at the top or the right where it is odd.
        for (var diagonal = 0; (4 * diagonal) + 4 < rows + columns + 4; diagonal++)
        {
            var sum = (4 * diagonal) + 4;
            var steps = Enumerable.Range(0, (sum / 2) + 1).Select(step => diagonal % 2 == 0 ? (sum - (2 * step), 2 * step) : ((2 * step) + 1, sum - (2 * step) - 1));

            foreach (var (row, column) in steps)
            {
                if (column == 0 && row == rows)
                {
                    Corner((rows - 1, 0), (rows - 1, 1), (rows - 1, 2), (0, columns - 2), (0, columns - 1), (1, columns - 1), (2, columns - 1), (3, columns - 1));
                }
                else if (column == 0 && row == rows - 2 && columns % 4 != 0)
                {
                    Corner((rows - 3, 0), (rows - 2, 0), (rows - 1, 0), (0, columns - 4), (0, columns - 3), (0, columns - 2), (0, columns - 1), (1, columns - 1));
                }
                else if (column == 0 && row == rows - 2 && columns % 8 == 4)
                {
                    Corner((rows - 3, 0), (rows - 2, 0), (rows - 1, 0), (0, columns - 2), (0, columns - 1), (1, columns - 1), (2, columns - 1), (3, columns - 1));
                }
                else if (column == 2 && row == rows + 4 && columns % 8 == 0)
                {
                    Corner((rows - 1, 0), (rows - 1, columns - 1), (0, columns - 3), (0, columns - 2), (0, columns - 1), (1, columns - 3), (1, columns - 2), (1, columns - 1));
                }

                Shape(row, column);
            }
        }

        Check(next == count, $"how many codewords it has, {next} and not {count}");
        var codewords = new byte[count];

        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                if (map[row, column] is { } bit)
                {
                    codewords[bit / 8] |= (byte)(dark[row][column] ? 128 >> (bit % 8) : 0);
                }
                else
                {
                    Check(row >= rows - 2 && column >= columns - 2 && dark[row][column] == (rows - row == columns - column), "the corner left over");
                }
            }
        }

        return codewords;
    }

    /// <summary>Shows each block to be a word of the code: every tenth codeword of data, say, from one of the first ten, then every tenth of correction.</summary>
    /// <remarks>ISO/IEC 16022 begins again with the first block at the correction, the 144 by 144's too, where some encoders go on from the ninth.</remarks>
    private static void CheckCorrection(byte[] codewords, int data, int blocks)
    {
        for (var block = 0; block < blocks; block++)
        {
            var word = codewords.Where((_, place) => (place < data ? place : place - data) % blocks == block).ToArray();
            var correction = (codewords.Length - data) / blocks;

            for (var (root, power) = (2, 1); power <= correction; root = Times(root, 2), power++)
            {
                Check(word.Aggregate(0, (value, codeword) => Times(value, root) ^ codeword) == 0, $"the correction of its block {block}");
            }
        }
    }

    private static int Times(int left, int right)
    {
        var product = 0;

        for (; right != 0; right >>= 1)
        {
            product ^= (right & 1) != 0 ? left : 0;
            left = (left << 1) ^ (left >= 128 ? 0b1_0010_1101 : 0);
        }

        return product;
    }

    private static DataMatrixReader Decode(byte[] data)
    {
        var content = new List<byte>();
        var encodations = "";
        var place = 0;
        var declares = data is [241, 27, ..];
        var gs1 = data is [232, ..];
        var separators = 0;
        place += declares ? 2 : gs1 ? 1 : 0;

        while (place < data.Length && data[place] != 129)
        {
            var codeword = data[place++];

            switch (codeword)
            {
                case 230 or 239 or 238:
                    encodations += codeword switch { 230 => 'C', 239 => 'T', _ => 'X' };
                    Triplets(codeword);
                    break;
                case 240:
                    encodations += 'E';
                    Edifact();
                    break;
                case 231:
                    encodations += 'B';
                    Bytes();
                    break;
                default:
                    encodations += encodations.EndsWith('A') ? "" : "A";
                    Ascii(codeword);
                    break;
            }
        }

        var used = place;

        for (; place < data.Length; place++)
        {
            var pad = place == used ? 129 : data[place] - ((149 * (place + 1) % 253) + 1);
            Check((pad is 129 or 129 - 254) && (place != used || data[place] == 129), "its pads");
        }

        // A scanner gives the character itself as it gives FNC1: only the codewords tell them apart.
        Check(!gs1 || content.Count(static value => value == 0x1D) == separators, "a separator that is no FNC1");
        return new([.. content], declares, gs1, encodations, used, data.Length);

        void Ascii(int codeword)
        {
            switch (codeword)
            {
                case <= 128:
                    content.Add((byte)(codeword - 1));
                    break;
                case <= 229:
                    content.AddRange([(byte)('0' + ((codeword - 130) / 10)), (byte)('0' + ((codeword - 130) % 10))]);
                    break;
                case 232 when gs1:
                    content.Add(0x1D);
                    separators++;
                    break;
                case 235:
                    content.Add((byte)(data[place++] + 127));
                    break;
                default:
                    throw new InvalidOperationException($"The codeword {codeword} is none we write in ASCII.");
            }
        }

        void Triplets(int latch)
        {
            var (shift, upper) = (0, 0);

            // The last codeword of a symbol is in ASCII, but for the one that ends the encodation where nothing is left to say.
            while (data.Length - place > 1 || (data.Length - place == 1 && data[place] == 254))
            {
                if (data[place] == 254)
                {
                    place++;
                    return;
                }

                var group = (data[place] << 8) + data[place + 1] - 1;
                place += 2;

                foreach (var value in new[] { group / 1600, group / 40 % 40, group % 40 })
                {
                    Value(value);
                }
            }

            Check(upper == 0, "an upper shift with nothing after");

            void Value(int value)
            {
                if (latch == 238)
                {
                    content.Add((byte)(value < 4 ? "\r*> "[value] : value < 14 ? '0' + value - 4 : 'A' + value - 14));
                    return;
                }

                if (shift == 0 && value < 3)
                {
                    shift = value + 1;
                    return;
                }

                if (shift == 2 && value == 30)
                {
                    (shift, upper) = (0, 128);
                    return;
                }

                separators += shift == 2 && value == 27 && gs1 ? 1 : 0;
                var (capital, small) = latch == 230 ? ('A', "`abcdefghijklmnopqrstuvwxyz{|}~\u007f") : ('a', "`ABCDEFGHIJKLMNOPQRSTUVWXYZ{|}~\u007f");
                var character = shift switch
                {
                    1 => value,
                    2 when value == 27 && gs1 => 0x1D,
                    2 => "!\"#$%&'()*+,-./:;<=>?@[\\]^_"[value],
                    3 => small[value],
                    _ => value == 3 ? ' ' : value < 14 ? '0' + value - 4 : capital + value - 14,
                };
                content.Add((byte)(character + upper));
                (shift, upper) = (0, 0);
            }
        }

        void Edifact()
        {
            while (data.Length - place > 2)
            {
                var group = (data[place] << 16) + (data[place + 1] << 8) + data[place + 2];

                for (var character = 0; character < 4; character++)
                {
                    var value = group >> (18 - (6 * character)) & 0x3F;

                    if (value == 31)
                    {
                        place += int.Min(character + 1, 3);
                        return;
                    }

                    content.Add((byte)(value < 32 ? value + 64 : value));
                }

                place += 3;
            }
        }

        void Bytes()
        {
            var length = Byte();
            length = length == 0 ? data.Length - place : length < 250 ? length : ((length - 249) * 250) + Byte();

            for (; length > 0; length--)
            {
                content.Add((byte)Byte());
            }
        }

        int Byte() => (byte)(data[place++] - ((149 * place % 255) + 1));
    }

    private static void Check(bool holds, string what)
    {
        if (!holds)
        {
            throw new InvalidOperationException($"The code is wrong in {what}.");
        }
    }
}
