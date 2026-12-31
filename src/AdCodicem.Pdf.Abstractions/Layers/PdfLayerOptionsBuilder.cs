using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Layers;

/// <summary>
/// Builds a <see cref="PdfLayerOptions"/> a call at a time, from its defaults (<see cref="PdfLayerOptions.CreateBuilder"/>) or from an instance
/// (<see cref="PdfLayerOptions.ToBuilder"/>).
/// </summary>
/// <remarks>A builder is not safe to share between threads; what <see cref="Build"/> gives is.</remarks>
public sealed class PdfLayerOptionsBuilder
{
    private PdfLayerOptions _options;

    internal PdfLayerOptionsBuilder(PdfLayerOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfLayerOptions.Visibility"/> to <see cref="PdfVisibility.EverywhereAlike"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLayerOptionsBuilder Everywhere()
    {
        _options = _options with { Visibility = PdfVisibility.EverywhereAlike };
        return this;
    }

    /// <summary>Sets <see cref="PdfLayerOptions.Visibility"/> to <see cref="PdfVisibility.OnlyWhenPrinted"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLayerOptionsBuilder PrintedOnly()
    {
        _options = _options with { Visibility = PdfVisibility.OnlyWhenPrinted };
        return this;
    }

    /// <summary>Sets <see cref="PdfLayerOptions.Visibility"/> to <see cref="PdfVisibility.OnlyOnScreen"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLayerOptionsBuilder ShownOnly()
    {
        _options = _options with { Visibility = PdfVisibility.OnlyOnScreen };
        return this;
    }

    /// <summary>Sets <see cref="PdfLayerOptions.IsVisible"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLayerOptionsBuilder Visible()
    {
        _options = _options with { IsVisible = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfLayerOptions.IsVisible"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLayerOptionsBuilder Hidden()
    {
        _options = _options with { IsVisible = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfLayerOptions.IsLocked"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLayerOptionsBuilder Unlocked()
    {
        _options = _options with { IsLocked = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfLayerOptions.IsLocked"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLayerOptionsBuilder Locked()
    {
        _options = _options with { IsLocked = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfLayerOptions.IsListedInPanel"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLayerOptionsBuilder ListedInPanel()
    {
        _options = _options with { IsListedInPanel = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfLayerOptions.IsListedInPanel"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLayerOptionsBuilder LeftOutOfPanel()
    {
        _options = _options with { IsListedInPanel = false };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfLayerOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    /// <param name="options">The options it starts from.</param>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfLayerOptions Apply(PdfLayerOptions options, Action<PdfLayerOptionsBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfLayerOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
