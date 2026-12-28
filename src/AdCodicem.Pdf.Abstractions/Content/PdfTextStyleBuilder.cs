using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// Builds a <see cref="PdfTextStyle"/> a call at a time, from its defaults (<see cref="PdfTextStyle.CreateBuilder"/>) or from an
/// instance (<see cref="PdfTextStyle.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfTextStyleBuilder
{
    private PdfTextStyle _options;

    internal PdfTextStyleBuilder(PdfTextStyle options) => _options = options;

    /// <summary>Has the text drawn with a face of the first of <paramref name="families"/> that has one.</summary>
    /// <param name="families">The families, the preferred one first, generic ones included.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException">No family is given, or one is the default value.</exception>
    public PdfTextStyleBuilder InFamily(params ReadOnlySpan<PdfFontFamily> families)
    {
        _options = _options with { Font = PdfTextFont.OfFamily(families) };
        return this;
    }

    /// <summary>Has the text drawn with one of the 14 fonts every reader has, which the document does not embed.</summary>
    /// <param name="font">The font.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="font"/> is the default value.</exception>
    public PdfTextStyleBuilder UseStandardFont(PdfStandardFont font)
    {
        _options = _options with { Font = PdfTextFont.Standard(font) };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.Size"/>.</summary>
    /// <param name="points">The size, in points.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfTextStyle.Size"/> refuses the value.</exception>
    public PdfTextStyleBuilder OfSize(double points)
    {
        _options = _options with { Size = points };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.Weight"/> to <see cref="PdfFontWeight.Regular"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextStyleBuilder Regular()
    {
        _options = _options with { Weight = PdfFontWeight.Regular };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.Weight"/> to <see cref="PdfFontWeight.Bold"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextStyleBuilder Bold()
    {
        _options = _options with { Weight = PdfFontWeight.Bold };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.Weight"/>.</summary>
    /// <param name="weight">The weight.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><see cref="PdfTextStyle.Weight"/> refuses the value.</exception>
    public PdfTextStyleBuilder OfWeight(PdfFontWeight weight)
    {
        _options = _options with { Weight = weight };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.Slope"/> to <see cref="PdfFontSlope.Upright"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextStyleBuilder Upright()
    {
        _options = _options with { Slope = PdfFontSlope.Upright };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.Slope"/> to <see cref="PdfFontSlope.Italic"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextStyleBuilder Italic()
    {
        _options = _options with { Slope = PdfFontSlope.Italic };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.Slope"/> to <see cref="PdfFontSlope.Oblique"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextStyleBuilder Oblique()
    {
        _options = _options with { Slope = PdfFontSlope.Oblique };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.Width"/>.</summary>
    /// <param name="width">The width.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><see cref="PdfTextStyle.Width"/> refuses the value.</exception>
    public PdfTextStyleBuilder OfWidth(PdfFontWidth width)
    {
        _options = _options with { Width = width };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.Color"/>.</summary>
    /// <param name="color">The color.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    public PdfTextStyleBuilder Colored(PdfColor color)
    {
        _options = _options with { Color = color };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.CharacterSpacing"/>.</summary>
    /// <param name="points">The room added after each character, in points.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfTextStyle.CharacterSpacing"/> refuses the value.</exception>
    public PdfTextStyleBuilder SpaceCharactersBy(double points)
    {
        _options = _options with { CharacterSpacing = points };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.WordSpacing"/>.</summary>
    /// <param name="points">The room added after each space, in points.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfTextStyle.WordSpacing"/> refuses the value.</exception>
    public PdfTextStyleBuilder SpaceWordsBy(double points)
    {
        _options = _options with { WordSpacing = points };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.HorizontalScale"/>.</summary>
    /// <param name="percentage">The percentage of their width the letters are drawn at.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfTextStyle.HorizontalScale"/> refuses the value.</exception>
    public PdfTextStyleBuilder ScaleHorizontallyTo(double percentage)
    {
        _options = _options with { HorizontalScale = percentage };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.Painting"/> to <see cref="PdfTextPainting.Filled"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextStyleBuilder Filled()
    {
        _options = _options with { Painting = PdfTextPainting.Filled };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.Painting"/> to <see cref="PdfTextPainting.Outlined"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextStyleBuilder Outlined()
    {
        _options = _options with { Painting = PdfTextPainting.Outlined };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.Painting"/> to <see cref="PdfTextPainting.Invisible"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextStyleBuilder Invisible()
    {
        _options = _options with { Painting = PdfTextPainting.Invisible };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.SynthesizeStyles"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextStyleBuilder SynthesizeStyles()
    {
        _options = _options with { SynthesizeStyles = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.SynthesizeStyles"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextStyleBuilder RefuseSynthesis()
    {
        _options = _options with { SynthesizeStyles = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfTextStyle.Language"/>.</summary>
    /// <param name="language">The language, as a BCP 47 tag.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="language"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfTextStyle.Language"/> refuses the value.</exception>
    public PdfTextStyleBuilder InLanguage(string language)
    {
        _options = _options with { Language = language ?? throw new ArgumentNullException(nameof(language)) };
        return this;
    }

    /// <summary>Leaves <see cref="PdfTextStyle.Language"/> not said.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextStyleBuilder WithoutLanguage()
    {
        _options = _options with { Language = null };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfTextStyle Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    /// <param name="options">The options it starts from.</param>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfTextStyle Apply(PdfTextStyle options, Action<PdfTextStyleBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfTextStyleBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
