using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Hyphenation;

namespace AdCodicem.Pdf.Html;

/// <summary>
/// Builds a <see cref="PdfRenderOptions"/> a call at a time, from its defaults (<see cref="PdfRenderOptions.CreateBuilder"/>) or from an instance
/// (<see cref="PdfRenderOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe to share between threads; what
/// <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfRenderOptionsBuilder
{
    private PdfRenderOptions _options;

    internal PdfRenderOptionsBuilder(PdfRenderOptions options) => _options = options;

    /// <summary>Changes <see cref="PdfRenderOptions.Resources"/>, from those this builder holds.</summary>
    /// <param name="configure">Names the places resources may come from.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfRenderOptionsBuilder LoadResources(Action<HtmlResourceOptionsBuilder> configure)
    {
        _options = _options with { Resources = HtmlResourceOptionsBuilder.Apply(_options.Resources, configure) };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderOptions.Resources"/> to <see cref="HtmlResourceOptions.Default"/>, which allows nothing.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfRenderOptionsBuilder RefuseResources()
    {
        _options = _options with { Resources = HtmlResourceOptions.Default };
        return this;
    }

    /// <summary>Adds a stylesheet that is a text to <see cref="PdfRenderOptions.Stylesheets"/>.</summary>
    /// <param name="css">The rules.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="css"/> is null.</exception>
    public PdfRenderOptionsBuilder AddStylesheet(string css) => Add(HtmlStylesheet.FromText(css));

    /// <summary>Adds a stylesheet that is a file to <see cref="PdfRenderOptions.Stylesheets"/>. What it imports is to be allowed (<see cref="LoadResources"/>).</summary>
    /// <param name="path">The file, read at each render, which fails where it cannot be.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty, or has the character U+0000.</exception>
    public PdfRenderOptionsBuilder AddStylesheetFile(string path) => Add(HtmlStylesheet.FromFile(path));

    /// <summary>Sets <see cref="PdfRenderOptions.PageSize"/>.</summary>
    /// <param name="size">The size.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="size"/> is null.</exception>
    public PdfRenderOptionsBuilder OnPagesOf(PdfPageSize size)
    {
        _options = _options with { PageSize = size ?? throw new ArgumentNullException(nameof(size)) };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderOptions.Margins"/>, the same on the four sides.</summary>
    /// <param name="margin">The margin, in points; 0 for none.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="margin"/> is negative or no finite number.</exception>
    public PdfRenderOptionsBuilder KeepMargins(double margin)
    {
        _options = _options with { Margins = new PdfPageMargins(margin) };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderOptions.Margins"/>, side by side, in the order CSS gives them.</summary>
    /// <param name="top">The margin at the top, in points.</param>
    /// <param name="right">The margin on the right.</param>
    /// <param name="bottom">The margin at the bottom.</param>
    /// <param name="left">The margin on the left.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A margin is negative or no finite number.</exception>
    public PdfRenderOptionsBuilder KeepMargins(double top, double right, double bottom, double left)
    {
        _options = _options with { Margins = new PdfPageMargins(top, right, bottom, left) };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderOptions.Resolution"/>.</summary>
    /// <param name="resolution">The resolution, <c>(PdfResolution)600</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="resolution"/> is the default value, which is no resolution.</exception>
    public PdfRenderOptionsBuilder AssumeResolution(PdfResolution resolution)
    {
        _options = _options with { Resolution = resolution };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderOptions.Hyphenator"/>.</summary>
    /// <param name="hyphenator">What cuts words, such as the <c>PdfHyphenator</c> of the package <c>AdCodicem.Pdf.Hyphenation</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hyphenator"/> is null.</exception>
    public PdfRenderOptionsBuilder HyphenateWith(IPdfHyphenator hyphenator)
    {
        ArgumentNullException.ThrowIfNull(hyphenator);
        _options = _options with { Hyphenator = hyphenator };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfRenderOptions.Hyphenator"/> to one that knows no language: words are cut at their soft hyphens alone, whatever hyphenator the application
    /// has elsewhere.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfRenderOptionsBuilder HyphenateNothing()
    {
        _options = _options with { Hyphenator = NoHyphenator.Instance };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderOptions.ReservedCounterDigits"/>.</summary>
    /// <param name="count">How many digits, from 1 to 10.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderOptions.ReservedCounterDigits"/> refuses the value.</exception>
    public PdfRenderOptionsBuilder ReserveCounterDigits(int count)
    {
        _options = _options with { ReservedCounterDigits = count };
        return this;
    }

    /// <summary>Changes <see cref="PdfRenderOptions.Generation"/>, from those this builder holds.</summary>
    /// <param name="configure">Sets how the PDF is written.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfRenderOptionsBuilder GenerateWith(Action<PdfGenerationOptionsBuilder> configure)
    {
        _options = _options with { Generation = PdfGenerationOptionsBuilder.Apply(_options.Generation, configure) };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderOptions.FindingCapacity"/>.</summary>
    /// <param name="count">The most findings a report keeps, zero or more.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderOptions.FindingCapacity"/> refuses the value.</exception>
    public PdfRenderOptionsBuilder KeepFindings(int count)
    {
        _options = _options with { FindingCapacity = count };
        return this;
    }

    /// <summary>Changes <see cref="PdfRenderOptions.Limits"/>, from those this builder holds.</summary>
    /// <param name="configure">Sets the limits to change.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfRenderOptionsBuilder Limit(Action<PdfRenderLimitsBuilder> configure)
    {
        _options = _options with { Limits = PdfRenderLimitsBuilder.Apply(_options.Limits, configure) };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderOptions.Limits"/> to <see cref="PdfRenderLimits.Unbounded"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfRenderOptionsBuilder WithoutLimits()
    {
        _options = _options with { Limits = PdfRenderLimits.Unbounded };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderOptions.ThrowOnLimit"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfRenderOptionsBuilder ThrowOnLimit()
    {
        _options = _options with { ThrowOnLimit = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderOptions.ThrowOnLimit"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfRenderOptionsBuilder ReportLimits()
    {
        _options = _options with { ThrowOnLimit = false };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfRenderOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    /// <param name="options">The options it starts from.</param>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfRenderOptions Apply(PdfRenderOptions options, Action<PdfRenderOptionsBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfRenderOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }

    private PdfRenderOptionsBuilder Add(HtmlStylesheet stylesheet)
    {
        _options = _options with { Stylesheets = [.. _options.Stylesheets, stylesheet] };
        return this;
    }
}
