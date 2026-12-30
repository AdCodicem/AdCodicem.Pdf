namespace AdCodicem.Pdf.Barcodes;

/// <summary>A code read in two directions, whose height follows from its width.</summary>
// QrCode and DataMatrix join here, each a sealed record that hands its modules to the constructor and says its quiet zone. Pdf417, whose
// rows are stacked, joins here too: a row of its matrix is a row of the symbol, and RowHeight says how many modules high it is.
public closed record MatrixBarcode : Barcode
{
    private protected MatrixBarcode(ModuleMatrix modules) => Modules = modules;

    /// <summary>Gets its modules, without the quiet zone.</summary>
    internal ModuleMatrix Modules { get; }

    /// <summary>Gets the light margin its standard asks for on each side, in modules.</summary>
    internal abstract int QuietZone { get; }

    /// <summary>Gets how many modules high a row of <see cref="Modules"/> is.</summary>
    internal virtual int RowHeight => 1;

    internal sealed override int WidthInModules => Modules.Columns + (2 * QuietZone);

    /// <summary>Gives the height the code has when it is drawn at a width.</summary>
    /// <param name="width">The width, in points, the quiet zone included.</param>
    /// <returns>The height, in points, the quiet zone included.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is under 0.001, or no finite number a reader holds.</exception>
    public double HeightForWidth(double width) =>
        Measures.Size(width, nameof(width)) * MatrixPainter.HeightInModules(Modules, QuietZone, RowHeight) / WidthInModules;
}
