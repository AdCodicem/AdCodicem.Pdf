namespace AdCodicem.Pdf.Validation;

/// <summary>Controls how a <see cref="IPdfValidator"/> validates documents.</summary>
public sealed record PdfValidatorOptions
{
    /// <summary>The options used when none are supplied.</summary>
    public static PdfValidatorOptions Default { get; } = new();

    /// <summary>Gets the profile documents are validated against. Defaults to <see cref="ValidationProfile.Structural"/>.</summary>
    public ValidationProfile Profile
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = ValidationProfile.Structural;

    /// <summary>
    /// Gets the largest number of findings a report keeps. A pathological file can have a fault in every
    /// object; beyond this number findings are counted, not kept, and the walks that find them do not write them, so that
    /// the validator holds no more findings than this whatever the file (#168). Defaults to 1,000; zero keeps none and still
    /// counts them.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int FindingCapacity
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    } = 1000;

    /// <summary>
    /// Gets a value indicating whether the rules that decode stream data run (<see cref="ValidationProfile.ContentRuleIds"/>).
    /// Defaults to true. Left out, they read no stream data and the report names them in
    /// <see cref="PdfValidationReport.SkippedRuleIds"/>; a validation then reads objects only, and costs memory and time in
    /// proportion to them rather than to what the streams decode to.
    /// </summary>
    /// <remarks>
    /// What the content rules decode across a document is bounded by <see cref="Documents.PdfReaderLimits.MaxContentCheckLength"/>
    /// (ADR 57). They say nothing of an encrypted document's streams, whose data waits for decryption.
    /// </remarks>
    public bool IncludeContentRules { get; init; } = true;

    /// <summary>Gives a builder that starts from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfValidatorOptionsBuilder CreateBuilder() => new(new PdfValidatorOptions());

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfValidatorOptionsBuilder ToBuilder() => new(this);
}
