using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Content;
using AdCodicem.ValueObjects;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Layers;

/// <summary>
/// Builds a <see cref="PdfLayerContext"/> a call at a time, from its defaults (<see cref="PdfLayerContext.CreateBuilder"/>) or from an instance
/// (<see cref="PdfLayerContext.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfLayerContextBuilder
{
    private PdfLayerContext _options;

    internal PdfLayerContextBuilder(PdfLayerContext options) => _options = options;

    /// <summary>Sets <see cref="PdfLayerContext.Zoom"/>.</summary>
    /// <param name="zoom">The magnification, 1 for 100 %.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="zoom"/> is not a finite number above 0.</exception>
    public PdfLayerContextBuilder AtZoom(double zoom)
    {
        _options = _options with { Zoom = PdfMagnification.Create(zoom) };
        return this;
    }

    /// <summary>Leaves <see cref="PdfLayerContext.Zoom"/> not given.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLayerContextBuilder WithoutZoom()
    {
        _options = _options with { Zoom = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfLayerContext.Language"/>.</summary>
    /// <param name="language">The reader's language, a BCP 47 tag such as <c>fr-FR</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="language"/> is null.</exception>
    /// <exception cref="ValueObjectException"><paramref name="language"/> is no language tag.</exception>
    public PdfLayerContextBuilder InLanguage(string language)
    {
        ArgumentNullException.ThrowIfNull(language);
        _options = _options with { Language = PdfLanguage.Create(language) };
        return this;
    }

    /// <summary>Leaves <see cref="PdfLayerContext.Language"/> not given.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLayerContextBuilder WithoutLanguage()
    {
        _options = _options with { Language = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfLayerContext.Individual"/>.</summary>
    /// <param name="name">The reader's name.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public PdfLayerContextBuilder ForIndividual(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        _options = _options with { Individual = name };
        return this;
    }

    /// <summary>Leaves <see cref="PdfLayerContext.Individual"/> not given.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLayerContextBuilder WithoutIndividual()
    {
        _options = _options with { Individual = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfLayerContext.Title"/>.</summary>
    /// <param name="title">The reader's title or position.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    public PdfLayerContextBuilder HoldingTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        _options = _options with { Title = title };
        return this;
    }

    /// <summary>Leaves <see cref="PdfLayerContext.Title"/> not given.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLayerContextBuilder WithoutTitle()
    {
        _options = _options with { Title = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfLayerContext.Organization"/>.</summary>
    /// <param name="organization">The reader's organization.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="organization"/> is null.</exception>
    public PdfLayerContextBuilder InOrganization(string organization)
    {
        ArgumentNullException.ThrowIfNull(organization);
        _options = _options with { Organization = organization };
        return this;
    }

    /// <summary>Leaves <see cref="PdfLayerContext.Organization"/> not given.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLayerContextBuilder WithoutOrganization()
    {
        _options = _options with { Organization = null };
        return this;
    }

    /// <summary>Gives the context as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfLayerContext Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    /// <param name="options">The context it starts from.</param>
    /// <param name="configure">Sets the context.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfLayerContext Apply(PdfLayerContext options, Action<PdfLayerContextBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfLayerContextBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
