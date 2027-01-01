using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Builds a <see cref="PdfFlattenOptions"/> a call at a time, from its defaults (<see cref="PdfFlattenOptions.CreateBuilder"/>) or from an
/// instance (<see cref="PdfFlattenOptions.ToBuilder"/>).
/// </summary>
/// <remarks>A builder is not safe to share between threads; what <see cref="Build"/> gives is.</remarks>
public sealed class PdfFlattenOptionsBuilder
{
    private PdfFlattenOptions _options;

    internal PdfFlattenOptionsBuilder(PdfFlattenOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfFlattenOptions.Mode"/> to <see cref="PdfFlattenMode.Everything"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFlattenOptionsBuilder Everything()
    {
        _options = _options with { Mode = PdfFlattenMode.Everything };
        return this;
    }

    /// <summary>Sets <see cref="PdfFlattenOptions.Mode"/> to <see cref="PdfFlattenMode.AsPrinted"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFlattenOptionsBuilder AsPrinted()
    {
        _options = _options with { Mode = PdfFlattenMode.AsPrinted };
        return this;
    }

    /// <summary>Sets <see cref="PdfFlattenOptions.Mode"/> to <see cref="PdfFlattenMode.AsShown"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFlattenOptionsBuilder AsShown()
    {
        _options = _options with { Mode = PdfFlattenMode.AsShown };
        return this;
    }

    /// <summary>Sets <see cref="PdfFlattenOptions.Filter"/> to the one that sets no condition.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFlattenOptionsBuilder EveryAnnotation()
    {
        _options = _options with { Filter = PdfAnnotationFilter.Default };
        return this;
    }

    /// <summary>Sets <see cref="PdfFlattenOptions.Filter"/>.</summary>
    /// <param name="filter">Which annotations are drawn.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filter"/> is null.</exception>
    public PdfFlattenOptionsBuilder Only(PdfAnnotationFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        _options = _options with { Filter = filter };
        return this;
    }

    /// <summary>Sets <see cref="PdfFlattenOptions.Filter"/> to the filter <paramref name="configure"/> builds.</summary>
    /// <param name="configure">Sets which annotations are drawn, from the filter this builder holds.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfFlattenOptionsBuilder Only(Action<PdfAnnotationFilterBuilder> configure) =>
        Only(PdfAnnotationFilterBuilder.Apply(_options.Filter, configure));

    /// <summary>Has what is drawn of an annotation in a layer stay in it (<see cref="PdfFlattenOptions.KeepsLayers"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFlattenOptionsBuilder KeepLayers()
    {
        _options = _options with { KeepsLayers = true };
        return this;
    }

    /// <summary>Has an annotation in a layer, or whose appearance is in one, drawn for good where the layer is shown, and dropped where it is not (<see cref="PdfFlattenOptions.KeepsLayers"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFlattenOptionsBuilder ApplyLayers()
    {
        _options = _options with { KeepsLayers = false };
        return this;
    }

    /// <summary>Has an annotation without an appearance given one first (<see cref="PdfFlattenOptions.DrawsMissingAppearances"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFlattenOptionsBuilder DrawMissingAppearances()
    {
        _options = _options with { DrawsMissingAppearances = true };
        return this;
    }

    /// <summary>Leaves an annotation without an appearance as it is (<see cref="PdfFlattenOptions.DrawsMissingAppearances"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFlattenOptionsBuilder LeaveMissingAppearances()
    {
        _options = _options with { DrawsMissingAppearances = false };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfFlattenOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    /// <param name="options">The options it starts from.</param>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfFlattenOptions Apply(PdfFlattenOptions options, Action<PdfFlattenOptionsBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfFlattenOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
