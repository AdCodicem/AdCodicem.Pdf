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

    /// <summary>
    /// Has the text drawn with a face of the first of <paramref name="families"/> that has one, of the weight, the width and the slope asked
    /// for, synthesized or not as it was said; after a standard font, regular, upright and of normal width, synthesized where it must be.
    /// </summary>
    /// <param name="families">The families, the preferred one first, generic ones included.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException">No family is given, or one is the default value.</exception>
    public PdfTextStyleBuilder InFamily(params ReadOnlySpan<PdfFontFamily> families)
    {
        _options = _options with
        {
            Font = _options.Font switch
            {
                PdfFamilyTextFont font => font.Among(families),
                PdfStandardTextFont => PdfTextFont.OfFamily(families),
            },
        };
        return this;
    }

    /// <summary>Has the text drawn with one of the 14 fonts every reader has, which the document does not embed.</summary>
    /// <remarks>
    /// It names the whole font, its weight and its slope included, whatever was said of them before. <see cref="Bold"/>, <see cref="Italic"/>
    /// and their like, said after it, take the font of the same family that is so: Helvetica, then bold, is Helvetica-Bold.
    /// </remarks>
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

    /// <summary>Has the text drawn with a regular face, of the families named or of the standard font's.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextStyleBuilder Regular() => OfWeight(PdfFontWeight.Regular);

    /// <summary>Has the text drawn with a bold face, of the families named or of the standard font's.</summary>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="InvalidOperationException">The text is drawn with <see cref="PdfStandardFont.Symbol"/> or <see cref="PdfStandardFont.ZapfDingbats"/>, which have one face.</exception>
    public PdfTextStyleBuilder Bold() => OfWeight(PdfFontWeight.Bold);

    /// <summary>Has the text drawn with a face of <paramref name="weight"/>, of the families named or of the standard font's.</summary>
    /// <param name="weight">The weight.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="weight"/> is the default value.</exception>
    /// <exception cref="InvalidOperationException">The text is drawn with a standard font, whose family has none of that weight: it is regular or bold, and a font of symbols regular alone.</exception>
    public PdfTextStyleBuilder OfWeight(PdfFontWeight weight)
    {
        _options = _options with
        {
            Font = _options.Font switch
            {
                PdfFamilyTextFont font => font with { Weight = weight },
                PdfStandardTextFont font => font.OfWeight(weight),
            },
        };
        return this;
    }

    /// <summary>Has the text drawn with an upright face, of the families named or of the standard font's.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfTextStyleBuilder Upright() => OfSlope(PdfFontSlope.Upright);

    /// <summary>Has the text drawn with an italic face, of the families named or of the standard font's, whose only leaning face it is.</summary>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="InvalidOperationException">The text is drawn with <see cref="PdfStandardFont.Symbol"/> or <see cref="PdfStandardFont.ZapfDingbats"/>, which have one face.</exception>
    public PdfTextStyleBuilder Italic() => OfSlope(PdfFontSlope.Italic);

    /// <summary>Has the text drawn with an oblique face, of the families named or of the standard font's, whose only leaning face it is.</summary>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="InvalidOperationException">The text is drawn with <see cref="PdfStandardFont.Symbol"/> or <see cref="PdfStandardFont.ZapfDingbats"/>, which have one face.</exception>
    public PdfTextStyleBuilder Oblique() => OfSlope(PdfFontSlope.Oblique);

    /// <summary>Has the text drawn with a face of <paramref name="width"/>, of the families named; a standard font has the normal one alone.</summary>
    /// <param name="width">The width.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="width"/> is the default value.</exception>
    /// <exception cref="InvalidOperationException">The text is drawn with a standard font, and the width is not the normal one.</exception>
    public PdfTextStyleBuilder OfWidth(PdfFontWidth width)
    {
        _options = _options with
        {
            Font = _options.Font switch
            {
                PdfFamilyTextFont font => font with { Width = width },
                PdfStandardTextFont font => font.OfWidth(width),
            },
        };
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

    /// <summary>Sets <see cref="PdfFamilyTextFont.SynthesizeStyles"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="InvalidOperationException">The text is drawn with a standard font, none of whose styles is imitated.</exception>
    public PdfTextStyleBuilder SynthesizeStyles() => Synthesize(true);

    /// <summary>Sets <see cref="PdfFamilyTextFont.SynthesizeStyles"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="InvalidOperationException">The text is drawn with a standard font, none of whose styles is imitated.</exception>
    public PdfTextStyleBuilder RefuseSynthesis() => Synthesize(false);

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

    private PdfTextStyleBuilder OfSlope(PdfFontSlope slope)
    {
        _options = _options with
        {
            Font = _options.Font switch
            {
                PdfFamilyTextFont font => font with { Slope = slope },
                PdfStandardTextFont font => font.OfSlope(slope),
            },
        };
        return this;
    }

    private PdfTextStyleBuilder Synthesize(bool isAllowed)
    {
        _options = _options with
        {
            Font = _options.Font switch
            {
                PdfFamilyTextFont font => font with { SynthesizeStyles = isAllowed },
                PdfStandardTextFont font => throw font.RefuseSynthesis(),
            },
        };
        return this;
    }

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
