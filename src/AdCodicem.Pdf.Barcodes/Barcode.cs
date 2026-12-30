namespace AdCodicem.Pdf.Barcodes;

/// <summary>A code that can be drawn: its content was checked and encoded when it was made. Immutable, and safe to share.</summary>
/// <remarks>
/// A <see cref="MatrixBarcode"/> is drawn at a width, its height following; a <see cref="LinearBarcode"/>, at a width and a height
/// (<see cref="BarcodeCanvasExtensions"/>).
/// </remarks>
public closed record Barcode
{
    /// <summary>Gets how many modules wide it is, its quiet zone included.</summary>
    internal abstract int WidthInModules { get; }

    /// <summary>Gives the width to draw the code at for its module, the width of its thinnest bar or the side of its squares, to have a size.</summary>
    /// <param name="module">The size of a module, in points: a point is 1/72 inch, 0.3528 mm.</param>
    /// <returns>The width of the code, in points, its quiet zone included.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="module"/> is under 0.001, or no finite number a reader holds.</exception>
    public double WidthAt(double module) => WidthInModules * Measures.Size(module, nameof(module));
}
