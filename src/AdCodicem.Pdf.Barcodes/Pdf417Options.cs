namespace AdCodicem.Pdf.Barcodes;

/// <summary>How a <see cref="Pdf417"/> is encoded. Immutable, and safe to share; built by <see cref="CreateBuilder"/>.</summary>
public sealed record Pdf417Options
{
    /// <summary>Gets the options of a code given none: the level recommended, the columns that balance it, and the full symbol.</summary>
    public static Pdf417Options Default { get; } = new();

    /// <summary>Gets how much the code corrects; a <see cref="Pdf417CorrectionAsNeeded"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public Pdf417Correction Correction
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Correction));
    } = new Pdf417CorrectionAsNeeded();

    /// <summary>Gets how wide the code is, in codewords; <see cref="Pdf417ColumnsAsNeeded"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public Pdf417Columns Columns
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Columns));
    } = new Pdf417ColumnsAsNeeded();

    /// <summary>
    /// Gets whether the end of the rows is left out, 34 modules of each, which makes the code narrower and easier to lose to damage; false by default. For
    /// labels kept clean, as in an office (ISO/IEC 15438, Annex G).
    /// </summary>
    public bool IsCompact { get; init; }

    /// <summary>
    /// Gets whether a text that is not all ASCII says that it is in UTF-8, in two codewords (ECI 26); true by default. Bytes never say what they are.
    /// </summary>
    /// <remarks>
    /// Without it a reader takes the bytes over 127 for ISO 8859-1, as the standard has it (5.4.3), or guesses: false is for readers that know no ECI.
    /// </remarks>
    public bool DeclareEncoding { get; init; } = true;

    /// <summary>Starts options from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static Pdf417OptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Starts options from these, which stay as they are.</summary>
    /// <returns>A builder that holds what these options hold.</returns>
    public Pdf417OptionsBuilder ToBuilder() => new(this);
}
