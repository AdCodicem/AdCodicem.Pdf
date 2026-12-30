namespace AdCodicem.Pdf.Barcodes;

/// <summary>A size of Data Matrix (ISO/IEC 16022, table 7).</summary>
/// <param name="Rows">How many modules high it is.</param>
/// <param name="Columns">How many modules wide it is.</param>
/// <param name="RegionRows">How many regions high it is.</param>
/// <param name="RegionColumns">How many regions wide it is.</param>
/// <param name="Data">How many codewords of data it has.</param>
/// <param name="Correction">How many codewords of correction each of its blocks has.</param>
/// <param name="Blocks">How many blocks its codewords are in.</param>
internal readonly record struct DataMatrixSize(int Rows, int Columns, int RegionRows, int RegionColumns, int Data, int Correction, int Blocks)
{
    /// <summary>How many numbers of <see cref="Squares"/> and <see cref="Rectangles"/> make a size.</summary>
    private const int Numbers = 7;

    private static ReadOnlySpan<short> Squares =>
    [
        10, 10, 1, 1, 3, 5, 1,
        12, 12, 1, 1, 5, 7, 1,
        14, 14, 1, 1, 8, 10, 1,
        16, 16, 1, 1, 12, 12, 1,
        18, 18, 1, 1, 18, 14, 1,
        20, 20, 1, 1, 22, 18, 1,
        22, 22, 1, 1, 30, 20, 1,
        24, 24, 1, 1, 36, 24, 1,
        26, 26, 1, 1, 44, 28, 1,
        32, 32, 2, 2, 62, 36, 1,
        36, 36, 2, 2, 86, 42, 1,
        40, 40, 2, 2, 114, 48, 1,
        44, 44, 2, 2, 144, 56, 1,
        48, 48, 2, 2, 174, 68, 1,
        52, 52, 2, 2, 204, 42, 2,
        64, 64, 4, 4, 280, 56, 2,
        72, 72, 4, 4, 368, 36, 4,
        80, 80, 4, 4, 456, 48, 4,
        88, 88, 4, 4, 576, 56, 4,
        96, 96, 4, 4, 696, 68, 4,
        104, 104, 4, 4, 816, 56, 6,
        120, 120, 6, 6, 1050, 68, 6,
        132, 132, 6, 6, 1304, 62, 8,
        144, 144, 6, 6, 1558, 62, 10,
    ];

    private static ReadOnlySpan<short> Rectangles =>
    [
        8, 18, 1, 1, 5, 7, 1,
        8, 32, 1, 2, 10, 11, 1,
        12, 26, 1, 1, 16, 14, 1,
        12, 36, 1, 2, 22, 18, 1,
        16, 36, 1, 2, 32, 24, 1,
        16, 48, 1, 2, 49, 28, 1,
    ];

    /// <summary>Gives the largest size of a shape.</summary>
    public static DataMatrixSize Largest(DataMatrixShape shape) => At(Of(shape)[^Numbers..]);

    /// <summary>Gives the smallest size of a shape that has so many codewords of data, which its largest has.</summary>
    public static DataMatrixSize Holding(int data, DataMatrixShape shape)
    {
        var sizes = Of(shape);
        var size = At(sizes);

        while (size.Data < data)
        {
            sizes = sizes[Numbers..];
            size = At(sizes);
        }

        return size;
    }

    private static ReadOnlySpan<short> Of(DataMatrixShape shape) => shape == DataMatrixShape.Rectangle ? Rectangles : Squares;

    private static DataMatrixSize At(ReadOnlySpan<short> numbers) =>
        new(numbers[0], numbers[1], numbers[2], numbers[3], numbers[4], numbers[5], numbers[6]);
}
