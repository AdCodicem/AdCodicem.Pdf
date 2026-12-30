namespace AdCodicem.Pdf.Barcodes;

/// <summary>Where the slip of a <see cref="SwissQrBill"/> is drawn, and what separates it. Immutable, and safe to share; built by <see cref="CreateBuilder"/>.</summary>
public sealed record SwissQrBillLayout
{
    /// <summary>Gets the layout of a slip given none: at the bottom left corner, with lines to cut along.</summary>
    public static SwissQrBillLayout Default { get; } = new();

    /// <summary>
    /// Gets whether lines with scissors on them show where to cut, above the slip and between the receipt and the payment part; <see langword="true"/> by
    /// default. A bill sent as a file has them, and one printed on perforated paper has not.
    /// </summary>
    public bool Scissors { get; init; } = true;

    /// <summary>Gets the left edge of the slip, in points; 0 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is no finite number a reader holds.</exception>
    public double X
    {
        get;
        init => field = Measures.Coordinate(value, nameof(X));
    }

    /// <summary>Gets the bottom edge of the slip, in points; 0 by default, as the guidelines ask: the slip lies at the foot of the bill.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is no finite number a reader holds.</exception>
    public double Y
    {
        get;
        init => field = Measures.Coordinate(value, nameof(Y));
    }

    /// <summary>Starts a layout from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static SwissQrBillLayoutBuilder CreateBuilder() => new(Default);

    /// <summary>Starts a layout from this one, which stays as it is.</summary>
    /// <returns>A builder that holds what this layout holds.</returns>
    public SwissQrBillLayoutBuilder ToBuilder() => new(this);
}
