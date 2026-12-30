namespace AdCodicem.Pdf.Barcodes;

/// <summary>The size a <see cref="BarcodeSpecification"/> gives a code, in points: what is asked, and what is not worked out.</summary>
internal static class SpecificationSize
{
    /// <summary>The longest side of a page (ISO 32000-1, Annex C), so of a code: what is drawn at any size up to it, text included, is written in numbers a reader holds.</summary>
    private const double Greatest = 14_400;

    private const double Millimeter = 72 / 25.4;

    /// <summary>Gives a linear code its size.</summary>
    /// <param name="code">The code.</param>
    /// <param name="width">The width asked, or null.</param>
    /// <param name="height">The height asked, or null.</param>
    /// <param name="showsText">Whether its text takes a part of the height.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is one the code cannot have.</exception>
    public static (double Width, double Height) Of(LinearBarcode code, double? width, double? height, bool showsText)
    {
        // The height of the bars of a retail code, at its nominal size, is GS1's: 22.85 mm, and 18.23 for an EAN-8.
        var (nominal, bars) = code switch
        {
            Code128 => (1, 15 * Millimeter),
            Ean8 => (Measures.RetailNominal, 18.23 * Millimeter),
            Ean13 or UpcA or UpcE => (Measures.RetailNominal, 22.85 * Millimeter),
        };
        var across = Side(width ?? double.Min(code.WidthAt(nominal), code.Widest), nameof(width));
        var module = Measures.Module(code, across, nameof(width));

        if (code is not Code128)
        {
            bars *= module / nominal;
        }

        return (across, Side(height ?? (showsText ? LinearPainter.HeightOver(bars, module) : bars), nameof(height)));
    }

    /// <summary>Gives a matrix code its size: as large as fits what is asked.</summary>
    /// <param name="code">The code.</param>
    /// <param name="width">The width asked, or null.</param>
    /// <param name="height">The height asked, or null.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is one the code cannot have.</exception>
    public static (double Width, double Height) Of(MatrixBarcode code, double? width, double? height)
    {
        var across = Side(width ?? (height is null ? code.WidthAt(1) : Greatest), nameof(width));
        var room = Side(height ?? Greatest, nameof(height));
        _ = Measures.Module(across, code.WidthInModules, nameof(width));

        if (room / code.HeightForWidth(1) is var fitting && fitting >= across)
        {
            return (across, code.HeightForWidth(across));
        }

        var least = code.HeightForWidth(code.WidthAt(Measures.Smallest));
        return room >= least
            ? (fitting, room)
            : throw new ArgumentOutOfRangeException(nameof(height), height, FormattableString.Invariant($"This code is {least:0.###} points high or more."));
    }

    private static double Side(double value, string name) =>
        value <= Greatest ? Measures.Size(value, name) : throw new ArgumentOutOfRangeException(name, value, "A code is 14,400 points wide and high at most, as a page is.");
}
