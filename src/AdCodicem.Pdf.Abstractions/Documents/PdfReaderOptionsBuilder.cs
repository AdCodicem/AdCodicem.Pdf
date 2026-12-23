namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfReaderOptions"/> a call at a time, from its defaults
/// (<see cref="PdfReaderOptions.CreateBuilder"/>) or from an instance (<see cref="PdfReaderOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfReaderOptionsBuilder
{
    private PdfReaderOptions _options;

    internal PdfReaderOptionsBuilder(PdfReaderOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfReaderOptions.ObjectCacheCapacity"/>.</summary>
    /// <param name="capacity">The capacity, zero or more.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderOptions.ObjectCacheCapacity"/> refuses the value.
    /// </exception>
    public PdfReaderOptionsBuilder CacheObjects(int capacity)
    {
        _options = _options with { ObjectCacheCapacity = capacity };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderOptions.DiagnosticCapacity"/>.</summary>
    /// <param name="capacity">The capacity, zero or more.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderOptions.DiagnosticCapacity"/> refuses the value.
    /// </exception>
    public PdfReaderOptionsBuilder KeepDiagnostics(int capacity)
    {
        _options = _options with { DiagnosticCapacity = capacity };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderOptions.ThrowOnEncrypted"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfReaderOptionsBuilder AcceptEncrypted()
    {
        _options = _options with { ThrowOnEncrypted = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderOptions.ThrowOnEncrypted"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfReaderOptionsBuilder RefuseEncrypted()
    {
        _options = _options with { ThrowOnEncrypted = true };
        return this;
    }

    /// <summary>Changes <see cref="PdfReaderOptions.Limits"/>, from those this builder holds.</summary>
    /// <param name="configure">Sets the limits to change.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfReaderOptionsBuilder Limit(Action<PdfReaderLimitsBuilder> configure)
    {
        var limits = PdfReaderLimitsBuilder.Apply(_options.Limits, configure);
        _options = _options with { Limits = limits };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderOptions.Limits"/> to <see cref="PdfReaderLimits.Unbounded"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfReaderOptionsBuilder WithoutLimits()
    {
        _options = _options with { Limits = PdfReaderLimits.Unbounded };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderOptions.ThrowOnLimit"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfReaderOptionsBuilder ThrowOnLimit()
    {
        _options = _options with { ThrowOnLimit = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderOptions.ThrowOnLimit"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfReaderOptionsBuilder ReportLimits()
    {
        _options = _options with { ThrowOnLimit = false };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfReaderOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfReaderOptions Apply(PdfReaderOptions options, Action<PdfReaderOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfReaderOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
