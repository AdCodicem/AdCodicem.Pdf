namespace AdCodicem.Pdf.Validation;

/// <summary>
/// Builds a <see cref="PdfValidatorOptions"/> a call at a time, from its defaults
/// (<see cref="PdfValidatorOptions.CreateBuilder"/>) or from an instance (<see cref="PdfValidatorOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfValidatorOptionsBuilder
{
    private PdfValidatorOptions _options;

    internal PdfValidatorOptionsBuilder(PdfValidatorOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfValidatorOptions.Profile"/>.</summary>
    /// <param name="profile">The profile.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><see cref="PdfValidatorOptions.Profile"/> refuses the value.</exception>
    public PdfValidatorOptionsBuilder ValidateAgainst(ValidationProfile profile)
    {
        _options = _options with { Profile = profile };
        return this;
    }

    /// <summary>Sets <see cref="PdfValidatorOptions.FindingCapacity"/>.</summary>
    /// <param name="capacity">How many findings a report keeps, zero or more.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfValidatorOptions.FindingCapacity"/> refuses the value.
    /// </exception>
    public PdfValidatorOptionsBuilder KeepFindings(int capacity)
    {
        _options = _options with { FindingCapacity = capacity };
        return this;
    }

    /// <summary>Sets <see cref="PdfValidatorOptions.IncludeContentRules"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfValidatorOptionsBuilder CheckContent()
    {
        _options = _options with { IncludeContentRules = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfValidatorOptions.IncludeContentRules"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfValidatorOptionsBuilder SkipContent()
    {
        _options = _options with { IncludeContentRules = false };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfValidatorOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfValidatorOptions Apply(PdfValidatorOptions options, Action<PdfValidatorOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfValidatorOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
