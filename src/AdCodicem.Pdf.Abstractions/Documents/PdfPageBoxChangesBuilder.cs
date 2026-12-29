using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfPageBoxChanges"/> a call at a time, from its defaults (<see cref="PdfPageBoxChanges.CreateBuilder"/>) or from an instance
/// (<see cref="PdfPageBoxChanges.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfPageBoxChangesBuilder
{
    private PdfPageBoxChanges _options;

    internal PdfPageBoxChangesBuilder(PdfPageBoxChanges options) => _options = options;

    /// <summary>Sets <see cref="PdfPageBoxChanges.Media"/> to <see cref="PdfBoxChange.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageBoxChangesBuilder KeepMedia()
    {
        _options = _options with { Media = PdfBoxChange.Keep };
        return this;
    }

    /// <summary>Gives the media box.</summary>
    /// <param name="box">The box, in the page's own units and coordinates.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="box"/> covers no area.</exception>
    public PdfPageBoxChangesBuilder Media(PdfRectangle box)
    {
        _options = _options with { Media = PdfBoxChange.Set(box) };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageBoxChanges.Crop"/> to <see cref="PdfBoxChange.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageBoxChangesBuilder KeepCrop()
    {
        _options = _options with { Crop = PdfBoxChange.Keep };
        return this;
    }

    /// <summary>Gives the crop box.</summary>
    /// <param name="box">The box, in the page's own units and coordinates.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="box"/> covers no area.</exception>
    public PdfPageBoxChangesBuilder Crop(PdfRectangle box)
    {
        _options = _options with { Crop = PdfBoxChange.Set(box) };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageBoxChanges.Crop"/> to <see cref="PdfBoxChange.Remove"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageBoxChangesBuilder RemoveCrop()
    {
        _options = _options with { Crop = PdfBoxChange.Remove };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageBoxChanges.Bleed"/> to <see cref="PdfBoxChange.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageBoxChangesBuilder KeepBleed()
    {
        _options = _options with { Bleed = PdfBoxChange.Keep };
        return this;
    }

    /// <summary>Gives the bleed box.</summary>
    /// <param name="box">The box, in the page's own units and coordinates.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="box"/> covers no area.</exception>
    public PdfPageBoxChangesBuilder Bleed(PdfRectangle box)
    {
        _options = _options with { Bleed = PdfBoxChange.Set(box) };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageBoxChanges.Bleed"/> to <see cref="PdfBoxChange.Remove"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageBoxChangesBuilder RemoveBleed()
    {
        _options = _options with { Bleed = PdfBoxChange.Remove };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageBoxChanges.Trim"/> to <see cref="PdfBoxChange.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageBoxChangesBuilder KeepTrim()
    {
        _options = _options with { Trim = PdfBoxChange.Keep };
        return this;
    }

    /// <summary>Gives the trim box.</summary>
    /// <param name="box">The box, in the page's own units and coordinates.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="box"/> covers no area.</exception>
    public PdfPageBoxChangesBuilder Trim(PdfRectangle box)
    {
        _options = _options with { Trim = PdfBoxChange.Set(box) };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageBoxChanges.Trim"/> to <see cref="PdfBoxChange.Remove"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageBoxChangesBuilder RemoveTrim()
    {
        _options = _options with { Trim = PdfBoxChange.Remove };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageBoxChanges.Art"/> to <see cref="PdfBoxChange.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageBoxChangesBuilder KeepArt()
    {
        _options = _options with { Art = PdfBoxChange.Keep };
        return this;
    }

    /// <summary>Gives the art box.</summary>
    /// <param name="box">The box, in the page's own units and coordinates.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="box"/> covers no area.</exception>
    public PdfPageBoxChangesBuilder Art(PdfRectangle box)
    {
        _options = _options with { Art = PdfBoxChange.Set(box) };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageBoxChanges.Art"/> to <see cref="PdfBoxChange.Remove"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageBoxChangesBuilder RemoveArt()
    {
        _options = _options with { Art = PdfBoxChange.Remove };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfPageBoxChanges Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    /// <param name="options">The options it starts from.</param>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfPageBoxChanges Apply(PdfPageBoxChanges options, Action<PdfPageBoxChangesBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfPageBoxChangesBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
