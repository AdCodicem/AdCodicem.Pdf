namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// Builds a <see cref="PdfFontOptions"/> a call at a time, from its defaults (<see cref="PdfFontOptions.CreateBuilder"/>) or from an
/// instance (<see cref="PdfFontOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfFontOptionsBuilder
{
    private PdfFontOptions _options;

    internal PdfFontOptionsBuilder(PdfFontOptions options) => _options = options;

    /// <summary>Has the font answer to one family, whatever it names its own.</summary>
    /// <param name="family">The family.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="family"/> is the default value.</exception>
    public PdfFontOptionsBuilder KnownAs(PdfFontFamily family)
    {
        _options = _options with { Family = family };
        return this;
    }

    /// <summary>Sets <see cref="PdfFontOptions.Weight"/>.</summary>
    /// <param name="weight">The weight.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="weight"/> is the default value.</exception>
    public PdfFontOptionsBuilder OfWeight(PdfFontWeight weight)
    {
        _options = _options with { Weight = weight };
        return this;
    }

    /// <summary>Sets <see cref="PdfFontOptions.Width"/>.</summary>
    /// <param name="width">The width.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="width"/> is the default value.</exception>
    public PdfFontOptionsBuilder OfWidth(PdfFontWidth width)
    {
        _options = _options with { Width = width };
        return this;
    }

    /// <summary>Sets <see cref="PdfFontOptions.Slope"/> to <see cref="PdfFontSlope.Upright"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFontOptionsBuilder Upright()
    {
        _options = _options with { Slope = PdfFontSlope.Upright };
        return this;
    }

    /// <summary>Sets <see cref="PdfFontOptions.Slope"/> to <see cref="PdfFontSlope.Italic"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFontOptionsBuilder Italic()
    {
        _options = _options with { Slope = PdfFontSlope.Italic };
        return this;
    }

    /// <summary>Sets <see cref="PdfFontOptions.Slope"/> to <see cref="PdfFontSlope.Oblique"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFontOptionsBuilder Oblique()
    {
        _options = _options with { Slope = PdfFontSlope.Oblique };
        return this;
    }

    /// <summary>Has the font answer to what it says of itself, and to nothing said here before.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFontOptionsBuilder AsDescribed()
    {
        _options = PdfFontOptions.Default;
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfFontOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfFontOptions Apply(PdfFontOptions options, Action<PdfFontOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfFontOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
