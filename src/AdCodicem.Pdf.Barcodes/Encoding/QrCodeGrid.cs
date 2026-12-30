namespace AdCodicem.Pdf.Barcodes;

/// <summary>The modules of a QR Code as they are placed, and the choice of its mask (ISO/IEC 18004, 6.3 and 7.7 to 7.10).</summary>
/// <remarks>Each module is kept twice, in its row and in its column, so that the rules that judge a mask read both a line at a time.</remarks>
internal readonly ref struct QrCodeGrid
{
    /// <summary>How many masks there are.</summary>
    public const int Masks = 8;

    /// <summary>How many modules a mask repeats after, along a row and along a column alike.</summary>
    private const int Period = 12;

    private readonly int _size;
    private readonly int _version;
    private readonly int _stride;
    private readonly Span<ulong> _rows;
    private readonly Span<ulong> _columns;

    /// <summary>The modules no mask changes: the patterns, and what the code says of itself.</summary>
    private readonly Span<ulong> _fixedRows;
    private readonly Span<ulong> _fixedColumns;

    /// <summary>Initializes a grid that has its patterns and its version, and no data.</summary>
    /// <param name="version">The version.</param>
    /// <param name="words">Its room: <see cref="Words"/> words at least.</param>
    public QrCodeGrid(int version, Span<ulong> words)
    {
        _version = version;
        _size = Size(version);
        _stride = ModuleMatrix.WordsPerRow(_size);
        var quarter = _size * _stride;
        words[..(4 * quarter)].Clear();
        _rows = words[..quarter];
        _columns = words.Slice(quarter, quarter);
        _fixedRows = words.Slice(2 * quarter, quarter);
        _fixedColumns = words.Slice(3 * quarter, quarter);
        PlacePatterns();
    }

    /// <summary>How far apart the centers of the alignment patterns are from the second on, for the versions from 2 (annex E).</summary>
    private static ReadOnlySpan<byte> AlignmentSteps =>
    [
        12, 16, 20, 24, 28, 16, 18, 20, 22, 24, 26, 28, 20, 22, 24, 24, 26, 28, 28, 22,
        24, 24, 26, 26, 28, 28, 24, 24, 26, 26, 26, 28, 28, 24, 26, 26, 26, 28, 28,
    ];

    /// <summary>Gives how many modules a side of a version has.</summary>
    public static int Size(int version) => 17 + (4 * version);

    /// <summary>Gives how many words a grid of a version works in.</summary>
    public static int Words(int version) => 4 * Size(version) * ModuleMatrix.WordsPerRow(Size(version));

    /// <summary>Places the codewords, two columns at a time from the right, up then down in turn, around what is fixed.</summary>
    /// <param name="codewords">The codewords; the few modules left over past them are light before the mask.</param>
    public void PlaceData(ReadOnlySpan<byte> codewords)
    {
        var bit = 0;
        var up = true;

        for (var right = _size - 1; right > 0; right -= 2, up = !up)
        {
            // The column of the vertical timing pattern is left out.
            right = right == 6 ? 5 : right;

            for (var step = 0; step < 2 * _size; step++)
            {
                var row = up ? _size - 1 - (step / 2) : step / 2;
                var column = right - (step % 2);

                if (!IsSet(_fixedRows, row, column))
                {
                    if (bit < codewords.Length * 8 && (codewords[bit / 8] >> (7 - (bit % 8)) & 1) != 0)
                    {
                        Set(_rows, _columns, row, column);
                    }

                    bit++;
                }
            }
        }
    }

    /// <summary>Applies the mask the rules penalize the least, the lowest number of several, and says it and the level in the code.</summary>
    /// <param name="level">The two bits of the level of correction.</param>
    /// <returns>The mask.</returns>
    public int Mask(int level)
    {
        var (best, least) = (0, int.MaxValue);

        for (var mask = 0; mask < Masks; mask++)
        {
            // The rules judge the whole symbol, what it says of its mask included.
            PlaceFormat(level, mask);
            var penalty = Penalty(mask);
            (best, least) = penalty < least ? (mask, penalty) : (best, least);
        }

        PlaceFormat(level, best);
        Span<int> patterns = stackalloc int[Period];
        Patterns(best, alongRows: true, patterns);

        for (var row = 0; row < _size; row++)
        {
            Masked(_rows, _fixedRows, patterns, row).Write(_rows.Slice(row * _stride, _stride));
        }

        return best;
    }

    /// <summary>Gives the code, once masked.</summary>
    public ModuleMatrix ToMatrix() => new(_size, _size, _rows);

    /// <summary>Tells whether a mask changes a module (table 10).</summary>
    private static bool Changes(int mask, int row, int column) => mask switch
    {
        0 => (row + column) % 2 == 0,
        1 => row % 2 == 0,
        2 => column % 3 == 0,
        3 => (row + column) % 3 == 0,
        4 => ((row / 2) + (column / 3)) % 2 == 0,
        5 => row * column % 6 == 0,
        6 => ((row * column % 2) + (row * column % 3)) % 2 == 0,
        _ => (((row + column) % 2) + (row * column % 3)) % 2 == 0,
    };

    /// <summary>Gives twelve bits of each of the first twelve lines of a mask, which say all of it.</summary>
    private static void Patterns(int mask, bool alongRows, Span<int> patterns)
    {
        for (var line = 0; line < Period; line++)
        {
            patterns[line] = 0;

            for (var place = 0; place < Period; place++)
            {
                patterns[line] |= Changes(mask, alongRows ? line : place, alongRows ? place : line) ? 1 << place : 0;
            }
        }
    }

    /// <summary>Gives the remainder of a number followed by zeros divided by a polynomial, both of bits: the correction of what a code says of itself.</summary>
    private static int Remainder(int value, int divisor, int degree)
    {
        var rest = value << degree;

        for (var bit = 30; bit >= degree; bit--)
        {
            rest ^= (rest >> bit & 1) != 0 ? divisor << (bit - degree) : 0;
        }

        return rest;
    }

    /// <summary>Gives the center of an alignment pattern along either side: the first at 6, the others from the far side backward.</summary>
    private int Alignment(int index, int count) => index == 0 ? 6 : _size - 7 - ((count - 1 - index) * AlignmentSteps[_version - 2]);

    private void PlacePatterns()
    {
        // The finder patterns, each in its light border, and the timing patterns between them.
        PlaceRings(3, 3, 4);
        PlaceRings(3, _size - 4, 4);
        PlaceRings(_size - 4, 3, 4);

        for (var place = 8; place < _size - 8; place++)
        {
            Place(6, place, place % 2 == 0);
            Place(place, 6, place % 2 == 0);
        }

        var count = _version == 1 ? 0 : (_version / 7) + 2;

        for (var index = 0; index < count * count; index++)
        {
            // Three of the corners have a finder pattern.
            if (index != 0 && index != count - 1 && index != count * (count - 1))
            {
                PlaceRings(Alignment(index / count, count), Alignment(index % count, count), 2);
            }
        }

        if (_version >= 7)
        {
            var information = (_version << 12) | Remainder(_version, 0x1F25, 12);

            for (var bit = 0; bit < 18; bit++)
            {
                var dark = (information >> bit & 1) != 0;
                Place(bit / 3, _size - 11 + (bit % 3), dark);
                Place(_size - 11 + (bit % 3), bit / 3, dark);
            }
        }

        // The place of the format, until the mask is known, and the one module by it that is always dark.
        PlaceFormat(0, 0);
        Place(_size - 8, 8, true);
    }

    /// <summary>Places a square of rings around a center: dark, but the second from the center, or from a finder pattern's core, and its border.</summary>
    private void PlaceRings(int row, int column, int reach)
    {
        for (var down = -reach; down <= reach; down++)
        {
            for (var across = -reach; across <= reach; across++)
            {
                var ring = int.Max(int.Abs(down), int.Abs(across));

                if ((uint)(row + down) < (uint)_size && (uint)(column + across) < (uint)_size)
                {
                    Place(row + down, column + across, reach == 2 ? ring != 1 : ring is not (2 or 4));
                }
            }
        }
    }

    /// <summary>Places what a code says of its level and of its mask, twice (7.9).</summary>
    private void PlaceFormat(int level, int mask)
    {
        var data = (level << 3) | mask;
        var format = ((data << 10) | Remainder(data, 0x537, 10)) ^ 0x5412;

        for (var bit = 0; bit < 15; bit++)
        {
            var dark = (format >> bit & 1) != 0;

            // Around the first finder pattern, stepping over the timing patterns; then beside the two others.
            var place = bit < 8 ? bit + (bit / 6) : 14 - bit + ((14 - bit) / 6);
            Place(bit < 8 ? place : 8, bit < 8 ? 8 : place, dark);
            Place(bit < 8 ? 8 : _size - 15 + bit, bit < 8 ? _size - 1 - bit : 8, dark);
        }
    }

    /// <summary>Gives what the four rules take off a code under a mask (7.8.3).</summary>
    /// <remarks>
    /// The light around the symbol counts as light in the third rule, and a pattern with light on both its sides counts once: the reading under which the
    /// standard's example, 01234567, has the mask it is printed with.
    /// </remarks>
    private int Penalty(int mask)
    {
        Span<int> rows = stackalloc int[Period];
        Span<int> columns = stackalloc int[Period];
        Patterns(mask, alongRows: true, rows);
        Patterns(mask, alongRows: false, columns);

        var pairs = BitLine.Ones(_size - 1);
        var above = default(BitLine);
        var (penalty, dark) = (0, 0);

        for (var index = 0; index < _size; index++)
        {
            var row = Masked(_rows, _fixedRows, rows, index);
            penalty += LinePenalty(row, pairs) + LinePenalty(Masked(_columns, _fixedColumns, columns, index), pairs);
            dark += row.Count;

            // Squares of four modules alike, each counted, however they overlap.
            if (index > 0)
            {
                penalty += 3 * (~(row ^ above) & ~(row ^ (row >> 1)) & ~(above ^ (above >> 1)) & pairs).Count;
            }

            above = row;
        }

        // Ten for each full twentieth the dark modules are away from a half.
        var modules = _size * _size;
        return penalty + (10 * (int.Abs((20 * dark) - (10 * modules)) / modules));
    }

    /// <summary>Gives what the rules of a line take off it: its runs of five or more alike, and what looks like a finder pattern.</summary>
    private static int LinePenalty(BitLine line, BitLine pairs)
    {
        // Where a module and the next four are alike: a run of n has n - 4 such places, in a row, and costs n - 2.
        var alike = ~(line ^ (line >> 1)) & pairs;
        var fives = alike & (alike >> 1);
        fives &= fives >> 2;
        var runs = fives.Count + (2 * (fives & ~(fives << 1)).Count);

        // Dark, light, three dark, light, dark, with four light modules on either side.
        var pattern = line & ~(line >> 1) & (line >> 2) & (line >> 3) & (line >> 4) & ~(line >> 5) & (line >> 6);
        var before = (line << 1) | (line << 2) | (line << 3) | (line << 4);
        var after = (line >> 7) | (line >> 8) | (line >> 9) | (line >> 10);
        return runs + (40 * (pattern & ~(before & after)).Count);
    }

    /// <summary>Gives a line under a mask, light past its last module as the margin is.</summary>
    private BitLine Masked(ReadOnlySpan<ulong> lines, ReadOnlySpan<ulong> fixedLines, ReadOnlySpan<int> patterns, int line) =>
        BitLine.Read(lines.Slice(line * _stride, _stride))
        ^ (BitLine.Repeat(patterns[line % Period]) & BitLine.Ones(_size) & ~BitLine.Read(fixedLines.Slice(line * _stride, _stride)));

    /// <summary>Places a module no mask changes.</summary>
    private void Place(int row, int column, bool dark)
    {
        Set(_fixedRows, _fixedColumns, row, column);
        _rows[(row * _stride) + (column / 64)] &= ~(1UL << (column % 64));
        _columns[(column * _stride) + (row / 64)] &= ~(1UL << (row % 64));

        if (dark)
        {
            Set(_rows, _columns, row, column);
        }
    }

    private void Set(Span<ulong> rows, Span<ulong> columns, int row, int column)
    {
        rows[(row * _stride) + (column / 64)] |= 1UL << (column % 64);
        columns[(column * _stride) + (row / 64)] |= 1UL << (row % 64);
    }

    private bool IsSet(ReadOnlySpan<ulong> rows, int row, int column) => (rows[(row * _stride) + (column / 64)] >> (column % 64) & 1) != 0;
}
