namespace AdCodicem.Pdf.Barcodes;

/// <summary>Makes the symbol of a PDF417: its shape, its correction and its modules (ISO/IEC 15438).</summary>
internal static class Pdf417Encoder
{
    /// <summary>The most codewords a symbol has, those of its correction included.</summary>
    public const int MaximumCodewords = 928;

    private const int MaximumRows = 90;

    /// <summary>The most data codewords, at the lowest level: the first says how many there are, and two correct.</summary>
    private const int MaximumData = MaximumCodewords - 3;

    /// <summary>What fills the symbol up.</summary>
    private const ushort Padding = 900;

    /// <summary>What says that the content is in UTF-8: the codeword before a number under 900, and that of UTF-8 (5.5.1).</summary>
    private static ReadOnlySpan<ushort> Utf8Declaration => [927, 26];

    /// <summary>The number whose powers the correction is built on.</summary>
    private const int Root = 3;

    /// <summary>What a symbol is made of.</summary>
    public readonly record struct Symbol(ModuleMatrix Modules, int Rows, Pdf417ColumnCount Columns, Pdf417CorrectionLevel Level);

    /// <summary>Encodes a content.</summary>
    /// <param name="content">The content.</param>
    /// <param name="options">The level, the columns and the kind asked.</param>
    /// <param name="declaresUtf8">Whether the symbol says that the content is in UTF-8.</param>
    /// <param name="name">What the caller names the content, for its refusal.</param>
    /// <exception cref="ArgumentException">The content is empty, or takes more than the symbol asked holds.</exception>
    public static Symbol Encode(ReadOnlySpan<byte> content, Pdf417Options options, bool declaresUtf8, string name)
    {
        if (content.IsEmpty)
        {
            throw new ArgumentException("A PDF417 needs a content, and none was given.", name);
        }

        if (content.Length > Pdf417Compaction.MaximumLength)
        {
            throw TooLong(content.Length, "bytes", name);
        }

        Span<ushort> codewords = stackalloc ushort[MaximumCodewords];
        var declared = declaresUtf8 ? Utf8Declaration : [];
        declared.CopyTo(codewords[1..]);
        var data = declared.Length + Pdf417Compaction.Encode(content, codewords[(1 + declared.Length)..(1 + MaximumData)]);
        var room = options.Columns switch
        {
            Pdf417ColumnsAsNeeded => MaximumCodewords,
            Pdf417FixedColumns asked => Room(asked.Count),
        };
        var level = options.Correction switch
        {
            Pdf417CorrectionAsNeeded => Recommended(data, room),
            Pdf417CorrectionAtLevel correction => correction.Level,
        };
        var needed = 1 + data + level.Codewords;

        if (needed > room)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"A PDF417 {Asked(options.Columns)}holds {int.Max(room - 1 - level.Codewords, 0)} data codewords at level {level}, and the content takes {data}."),
                name);
        }

        var columns = options.Columns switch
        {
            Pdf417ColumnsAsNeeded => Balanced(needed, options.IsCompact),
            Pdf417FixedColumns asked => asked.Count,
        };
        var rows = Rows(needed, columns, options.IsCompact);
        var total = rows * columns;
        var described = total - level.Codewords;
        codewords[0] = (ushort)described;
        codewords[(data + 1)..described].Fill(Padding);
        Correct(codewords[..described], codewords[described..total]);
        return new(Modules(codewords[..total], rows, columns, level, options.IsCompact), rows, columns, level);
    }

    /// <summary>Refuses a content longer than any symbol holds.</summary>
    public static ArgumentException TooLong(int length, string unit, string name) =>
        new(FormattableString.Invariant($"A PDF417 holds {Pdf417Compaction.MaximumLength} digits at most, fewer of anything else, and this content has {length} {unit}."), name);

    /// <summary>Gives how many codewords a symbol has at most, in so many columns.</summary>
    private static int Room(int columns) => int.Min(MaximumRows, MaximumCodewords / columns) * columns;

    /// <summary>Gives the level the standard recommends for so many data codewords (Table E.1), or the highest under it the symbol has room for.</summary>
    private static Pdf417CorrectionLevel Recommended(int data, int room)
    {
        var level = Pdf417CorrectionLevel.Create(data switch
        {
            <= 40 => 2,
            <= 160 => 3,
            <= 320 => 4,
            _ => 5,
        });

        while (level > 0 && 1 + data + level.Codewords > room)
        {
            level = Pdf417CorrectionLevel.Create(level - 1);
        }

        return level;
    }

    /// <summary>
    /// Gives the columns that make the symbol nearest to twice as wide as it is high, its quiet zone included; of two as near, the fewer.
    /// </summary>
    private static Pdf417ColumnCount Balanced(int needed, bool isCompact)
    {
        var (best, least) = (0, int.MaxValue);

        for (var columns = 1; columns <= Pdf417ColumnCount.Maximum; columns++)
        {
            if (needed > Room(columns))
            {
                continue;
            }

            const int Margins = 2 * Pdf417.Margin;
            var height = (Rows(needed, columns, isCompact) * Pdf417.RowModules) + Margins;
            var distance = int.Abs(RowWidth(columns, isCompact) + Margins - (2 * height));

            if (distance < least)
            {
                (best, least) = (columns, distance);
            }
        }

        return Pdf417ColumnCount.Create(best);
    }

    /// <summary>
    /// Gives the rows that hold so many codewords, three at least. A compact symbol has six: with fewer, its columns are said in one place, which nothing
    /// corrects (G.1).
    /// </summary>
    private static int Rows(int needed, int columns, bool isCompact) => int.Max(isCompact ? 6 : 3, (needed + columns - 1) / columns);

    /// <summary>Gives how many modules wide a row is: its start, its indicators, its codewords and its stop, or, compact, without the last indicator and with a stop of one bar.</summary>
    private static int RowWidth(int columns, bool isCompact) => ((columns + (isCompact ? 2 : 4)) * Pdf417Patterns.Width) + 1;

    /// <summary>
    /// Works out the codewords that correct the others: what is left of these, as a polynomial, once divided by the one whose roots are the first powers
    /// of <see cref="Root"/>, and its opposite taken.
    /// </summary>
    private static void Correct(ReadOnlySpan<ushort> data, Span<ushort> correction)
    {
        const int Prime = Pdf417Patterns.Values;

        // From the coefficient under the highest, which is 1, to the constant.
        Span<int> divisor = stackalloc int[correction.Length];
        divisor.Clear();
        var root = 1;

        for (var degree = 0; degree < divisor.Length; degree++)
        {
            root = root * Root % Prime;

            for (var index = degree; index >= 0; index--)
            {
                var higher = index == 0 ? 1 : divisor[index - 1];
                divisor[index] = (divisor[index] + ((Prime - root) * higher)) % Prime;
            }
        }

        correction.Clear();

        foreach (var codeword in data)
        {
            var factor = (codeword + correction[0]) % Prime;

            for (var index = 0; index < correction.Length; index++)
            {
                var next = index + 1 < correction.Length ? correction[index + 1] : 0;
                correction[index] = (ushort)((next + ((Prime - factor) * divisor[index])) % Prime);
            }
        }

        foreach (ref var codeword in correction)
        {
            codeword = (ushort)((Prime - codeword) % Prime);
        }
    }

    private static ModuleMatrix Modules(ReadOnlySpan<ushort> codewords, int rows, int columns, int level, bool isCompact)
    {
        var width = RowWidth(columns, isCompact);
        var stride = ModuleMatrix.WordsPerRow(width);
        Span<ulong> words = stackalloc ulong[rows * stride];
        words.Clear();

        for (var row = 0; row < rows; row++)
        {
            var modules = words.Slice(row * stride, stride);
            var place = 0;
            Add(modules, ref place, Pdf417Patterns.Start);
            Add(modules, ref place, Pdf417Patterns.Of(row, Indicator(row, row % 3, rows, columns, level)));

            foreach (var codeword in codewords.Slice(row * columns, columns))
            {
                Add(modules, ref place, Pdf417Patterns.Of(row, codeword));
            }

            if (isCompact)
            {
                Add(modules, ref place, 1);
            }
            else
            {
                Add(modules, ref place, Pdf417Patterns.Of(row, Indicator(row, (row + 2) % 3, rows, columns, level)));
                Add(modules, ref place, Pdf417Patterns.Stop);
            }
        }

        return new(rows, width, words);
    }

    /// <summary>
    /// Gives an indicator of a row: its number divided by 3, and one of three facts of the symbol, its rows, its level with what is left of its rows, and its columns.
    /// Three rows in a row say the three, the left ones in this order and the right ones from the last.
    /// </summary>
    private static int Indicator(int row, int fact, int rows, int columns, int level) => (30 * (row / 3)) + fact switch
    {
        0 => (rows - 1) / 3,
        1 => (level * 3) + ((rows - 1) % 3),
        _ => columns - 1,
    };

    /// <summary>Adds a symbol character to a row, the lowest bit first.</summary>
    private static void Add(Span<ulong> modules, ref int place, uint character)
    {
        var word = place / 64;
        var shift = place % 64;
        modules[word] |= (ulong)character << shift;

        // The last character is 18 modules wide, and its last module dark.
        if (shift > 64 - 18 && word + 1 < modules.Length)
        {
            modules[word + 1] |= (ulong)character >> (64 - shift);
        }

        place += Pdf417Patterns.Width;
    }

    private static string Asked(Pdf417Columns columns) => columns switch
    {
        Pdf417ColumnsAsNeeded => string.Empty,
        Pdf417FixedColumns { Count.Value: 1 } => "of one column ",
        Pdf417FixedColumns asked => FormattableString.Invariant($"of {asked.Count.Value} columns "),
    };
}
