namespace AdCodicem.Pdf.Documents;

/// <summary>The layout that fills a grid with the pages in order (<see cref="PdfImpositionLayout.Grid"/>). The last sheet may be left with empty cells.</summary>
public sealed record PdfGridLayout : PdfImpositionLayout
{
    /// <summary>The most columns, or rows, a grid has.</summary>
    private const int Most = 100;

    internal PdfGridLayout(int columns, int rows, PdfGridOrder order)
    {
        Columns = Count(columns, nameof(columns));
        Rows = Count(rows, nameof(rows));
        Order = Enum.IsDefined(order) ? order : throw new ArgumentOutOfRangeException(nameof(order), order, "The value is not an order of a grid.");
    }

    /// <summary>Gets how many columns the grid has.</summary>
    public int Columns { get; }

    /// <summary>Gets how many rows the grid has.</summary>
    public int Rows { get; }

    /// <summary>Gets in which order the pages fill the grid.</summary>
    public PdfGridOrder Order { get; }

    private static int Count(int value, string name) =>
        value is >= 1 and <= Most ? value : throw new ArgumentOutOfRangeException(name, value, "A grid has from 1 to 100 columns, and as many rows.");
}
