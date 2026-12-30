namespace AdCodicem.Pdf.Barcodes;

/// <summary>How a <see cref="QrCode"/> is encoded. Immutable, and safe to share; built by <see cref="CreateBuilder"/>.</summary>
public sealed record QrCodeOptions
{
    /// <summary>Gets the options of a code given none.</summary>
    public static QrCodeOptions Default { get; } = new();

    /// <summary>Gets the level of correction; <see cref="QrCodeCorrection.Medium"/> by default. It is never raised, even where the code has room left.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="QrCodeCorrection"/>'s.</exception>
    public QrCodeCorrection Correction
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Correction), value, "The value is not a level of correction.");
    } = QrCodeCorrection.Medium;

    /// <summary>
    /// Gets the smallest version the code may have; 1 by default. The code has the smallest from there that holds its content: asking for one makes
    /// codes of different contents the same size.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is the default of its type, or was made unchecked, and is no version.</exception>
    public QrCodeVersion MinimumVersion
    {
        get;
        init => field = value.Value is >= 1 and <= 40
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MinimumVersion), value.Value, "The value is not a version.");
    } = QrCodeVersion.Create(QrCodeVersion.Minimum);

    /// <summary>
    /// Gets a value indicating whether a text outside ASCII says that it is in UTF-8, by the ECI 26; true by default. Without it a reader guesses, and
    /// most guess right; a few readers know no ECI and refuse the code, and the guideline of a payment code may forbid one. A text in ASCII, whose bytes are the same in the encodings a reader
    /// may guess, never says it, nor do bytes.
    /// </summary>
    public bool DeclareEncoding { get; init; } = true;

    /// <summary>Gets a value indicating whether the content is one segment of bytes, digits and capitals included, as the guidelines of payment codes ask.</summary>
    internal bool InBytesAlone { get; init; }

    /// <summary>Starts options from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static QrCodeOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Starts options from these, which stay as they are.</summary>
    /// <returns>A builder that holds what these options hold.</returns>
    public QrCodeOptionsBuilder ToBuilder() => new(this);
}
