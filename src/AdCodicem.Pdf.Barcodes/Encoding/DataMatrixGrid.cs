namespace AdCodicem.Pdf.Barcodes;

/// <summary>The modules of a Data Matrix as its codewords are placed (ISO/IEC 16022, annex F).</summary>
/// <remarks>Places are counted without the borders of the regions, which are drawn around them.</remarks>
internal readonly ref struct DataMatrixGrid
{
    private readonly DataMatrixSize _size;
    private readonly int _stride;
    private readonly int _rows;
    private readonly int _columns;
    private readonly Span<ulong> _modules;
    private readonly Span<ulong> _taken;

    /// <summary>Initializes a grid that has the borders of its regions, and no codeword.</summary>
    /// <param name="size">The size of the symbol.</param>
    /// <param name="words">Its room: <see cref="Words"/> words at least.</param>
    public DataMatrixGrid(DataMatrixSize size, Span<ulong> words)
    {
        _size = size;
        _stride = ModuleMatrix.WordsPerRow(size.Columns);
        _rows = size.Rows - (2 * size.RegionRows);
        _columns = size.Columns - (2 * size.RegionColumns);
        var half = size.Rows * _stride;
        words[..(2 * half)].Clear();
        _modules = words[..half];
        _taken = words.Slice(half, half);
        PlaceBorders();
    }

    /// <summary>Where the eight bits of a codeword are, from the place of its last: up, then left.</summary>
    private static ReadOnlySpan<byte> Shape => [2, 2, 2, 1, 1, 2, 1, 1, 1, 0, 0, 2, 0, 1, 0, 0];

    /// <summary>
    /// Where they are for the four codewords a corner breaks, a row and a column for each bit: from the top and the left, or from the bottom and the
    /// right where negative.
    /// </summary>
    private static ReadOnlySpan<sbyte> Corners =>
    [
        -1, 0, -1, 1, -1, 2, 0, -2, 0, -1, 1, -1, 2, -1, 3, -1,
        -3, 0, -2, 0, -1, 0, 0, -4, 0, -3, 0, -2, 0, -1, 1, -1,
        -3, 0, -2, 0, -1, 0, 0, -2, 0, -1, 1, -1, 2, -1, 3, -1,
        -1, 0, -1, -1, 0, -3, 0, -2, 0, -1, 1, -3, 1, -2, 1, -1,
    ];

    /// <summary>Gives how many words a grid of a size needs.</summary>
    public static int Words(DataMatrixSize size) => 2 * size.Rows * ModuleMatrix.WordsPerRow(size.Columns);

    /// <summary>Places the codewords along diagonals, up to the right then down to the left in turn, from the left side.</summary>
    /// <param name="codewords">All the codewords of the symbol, which fill it.</param>
    public void Place(ReadOnlySpan<byte> codewords)
    {
        var next = 0;
        var (row, column) = (4, 0);

        while (row < _rows || column < _columns)
        {
            var corner = (row - _rows, column, _columns % 8) switch
            {
                (0, 0, _) => 0,
                (-2, 0, 2 or 6) => 1,
                (-2, 0, 4) => 2,
                (4, 2, 0) => 3,
                _ => -1,
            };

            if (corner >= 0)
            {
                PlaceCorner(corner, codewords[next++]);
            }

            do
            {
                next += TryPlace(row, column, codewords, next);
                (row, column) = (row - 2, column + 2);
            }
            while (row >= 0 && column < _columns);

            (row, column) = (row + 1, column + 3);

            do
            {
                next += TryPlace(row, column, codewords, next);
                (row, column) = (row + 2, column - 2);
            }
            while (row < _rows && column >= 0);

            (row, column) = (row + 3, column + 1);
        }

        // Four modules are left over in the last corner of some sizes: two of them dark, on the diagonal.
        if (!IsTaken(_rows - 1, _columns - 1))
        {
            Set(_rows - 1, _columns - 1, dark: true);
            Set(_rows - 2, _columns - 2, dark: true);
        }
    }

    /// <summary>Gives the modules.</summary>
    public ModuleMatrix ToMatrix() => new(_size.Rows, _size.Columns, _modules);

    private void PlaceBorders()
    {
        var (height, width) = (_size.Rows / _size.RegionRows, _size.Columns / _size.RegionColumns);

        // Dark at the left and at the bottom of each region; one module in two at the top and at the right.
        for (var row = 0; row < _size.Rows; row++)
        {
            for (var column = 0; column < _size.Columns; column++)
            {
                if (column % width == 0 || row % height == height - 1 || (row % height == 0 && column % 2 == 0) || (column % width == width - 1 && row % 2 == 1))
                {
                    Darken(row, column);
                }
            }
        }
    }

    private void PlaceCorner(int corner, byte codeword)
    {
        var places = Corners.Slice(16 * corner, 16);

        for (var bit = 0; bit < 8; bit++)
        {
            var (row, column) = (places[2 * bit], places[(2 * bit) + 1]);
            Set(row < 0 ? row + _rows : row, column < 0 ? column + _columns : column, (codeword >> (7 - bit) & 1) != 0);
        }
    }

    /// <summary>Places a codeword whose last bit is at a place, where that is in the symbol, which no diagonal leaves by the left, and not taken.</summary>
    /// <returns>How many are placed, 1 or 0.</returns>
    private int TryPlace(int lastRow, int lastColumn, ReadOnlySpan<byte> codewords, int next)
    {
        if (lastRow < 0 || lastRow >= _rows || lastColumn >= _columns || IsTaken(lastRow, lastColumn))
        {
            return 0;
        }

        for (var bit = 0; bit < 8; bit++)
        {
            var (row, column) = (lastRow - Shape[2 * bit], lastColumn - Shape[(2 * bit) + 1]);

            // What goes past the top comes back at the bottom, and what goes past the left at the right, a little aside.
            if (row < 0)
            {
                row += _rows;
                column += 4 - ((_rows + 4) % 8);
            }

            if (column < 0)
            {
                column += _columns;
                row += 4 - ((_columns + 4) % 8);
            }

            Set(row, column, (codewords[next] >> (7 - bit) & 1) != 0);
        }

        return 1;
    }

    private bool IsTaken(int row, int column) => (_taken[(row * _stride) + (column / 64)] >> (column % 64) & 1) != 0;

    private void Set(int row, int column, bool dark)
    {
        _taken[(row * _stride) + (column / 64)] |= 1UL << (column % 64);

        if (dark)
        {
            var (height, width) = ((_size.Rows / _size.RegionRows) - 2, (_size.Columns / _size.RegionColumns) - 2);
            Darken(row + (row / height * 2) + 1, column + (column / width * 2) + 1);
        }
    }

    private void Darken(int row, int column) => _modules[(row * _stride) + (column / 64)] |= 1UL << (column % 64);
}
