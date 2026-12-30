namespace AdCodicem.Pdf.Barcodes;

/// <summary>The columns given: few for a tall code, many for a wide one.</summary>
public sealed record Pdf417FixedColumns : Pdf417Columns
{
    /// <summary>Initializes a number of columns.</summary>
    /// <param name="count">How many.</param>
    /// <exception cref="ValueObjects.ValueObjectException"><paramref name="count"/> was never set.</exception>
    // The default of the structure is no count: an array that was not filled holds one.
    public Pdf417FixedColumns(Pdf417ColumnCount count) => Count = Pdf417ColumnCount.Create(count);

    /// <summary>Gets how many.</summary>
    public Pdf417ColumnCount Count { get; }
}
