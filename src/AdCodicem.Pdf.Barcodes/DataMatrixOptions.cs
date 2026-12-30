namespace AdCodicem.Pdf.Barcodes;

/// <summary>How a <see cref="DataMatrix"/> is encoded. Immutable, and safe to share; built by <see cref="CreateBuilder"/>.</summary>
public sealed record DataMatrixOptions
{
    /// <summary>Gets the options of a code given none.</summary>
    public static DataMatrixOptions Default { get; } = new();

    /// <summary>Gets the shape of the code; <see cref="DataMatrixShape.Square"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="DataMatrixShape"/>'s.</exception>
    public DataMatrixShape Shape
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Shape), value, "The value is not a shape of a Data Matrix.");
    } = DataMatrixShape.Square;

    /// <summary>
    /// Gets a value indicating whether a text outside ASCII says that it is in UTF-8, by the ECI 26; true by default. Without it a reader guesses, and
    /// many take the bytes for Latin-1; a few readers know no ECI. A text in ASCII never says it, nor do bytes.
    /// </summary>
    public bool DeclareEncoding { get; init; } = true;

    /// <summary>Starts options from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static DataMatrixOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Starts options from these, which stay as they are.</summary>
    /// <returns>A builder that holds what these options hold.</returns>
    public DataMatrixOptionsBuilder ToBuilder() => new(this);
}
