namespace AdCodicem.Pdf.Html;

/// <summary>
/// Builds a <see cref="PdfRenderLimits"/> a call at a time, from its defaults (<see cref="PdfRenderLimits.CreateBuilder"/>) or from an instance
/// (<see cref="PdfRenderLimits.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe to share between threads; what
/// <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfRenderLimitsBuilder
{
    private PdfRenderLimits _options;

    internal PdfRenderLimitsBuilder(PdfRenderLimits options) => _options = options;

    /// <summary>Sets <see cref="PdfRenderLimits.MaxPages"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxPages"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapPages(int limit)
    {
        _options = _options with { MaxPages = limit };
        return this;
    }

    /// <summary>Gives the limits as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfRenderLimits Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfRenderLimits Apply(PdfRenderLimits options, Action<PdfRenderLimitsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfRenderLimitsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
