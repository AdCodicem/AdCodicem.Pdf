namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfOutlineJsonOptions"/> a call at a time, from its defaults
/// (<see cref="PdfOutlineJsonOptions.CreateBuilder"/>) or from an instance (<see cref="PdfOutlineJsonOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfOutlineJsonOptionsBuilder
{
    private PdfOutlineJsonOptions _options;

    internal PdfOutlineJsonOptionsBuilder(PdfOutlineJsonOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfOutlineJsonOptions.MaxDepth"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfOutlineJsonOptions.MaxDepth"/> refuses the value.</exception>
    public PdfOutlineJsonOptionsBuilder CapDepth(int limit)
    {
        _options = _options with { MaxDepth = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfOutlineJsonOptions.MaxItems"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfOutlineJsonOptions.MaxItems"/> refuses the value.</exception>
    public PdfOutlineJsonOptionsBuilder CapItems(int limit)
    {
        _options = _options with { MaxItems = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfOutlineJsonOptions.MaxTitleLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfOutlineJsonOptions.MaxTitleLength"/> refuses the value.</exception>
    public PdfOutlineJsonOptionsBuilder CapTitleLength(int limit)
    {
        _options = _options with { MaxTitleLength = limit };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfOutlineJsonOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfOutlineJsonOptions Apply(PdfOutlineJsonOptions options, Action<PdfOutlineJsonOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfOutlineJsonOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
