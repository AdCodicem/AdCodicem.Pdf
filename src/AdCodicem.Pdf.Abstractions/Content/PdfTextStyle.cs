using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Content;

/// <summary>How a text looks: its font, its size, its color and its spacing. Immutable, and safe to share.</summary>
public sealed record PdfTextStyle
{
    /// <summary>Gets the style of a text given none: sans-serif, regular, 12 points, black.</summary>
    public static PdfTextStyle Default { get; } = new();

    /// <summary>Gets what the text is drawn with; the generic family <see cref="PdfFontFamily.SansSerif"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfTextFont Font
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Font));
            field = value;
        }
    } = PdfTextFont.OfFamily(PdfFontFamily.SansSerif);

    /// <summary>
    /// Gets how heavy the face taken in the font's families is; <see cref="PdfFontWeight.Regular"/> by default. A standard font has the
    /// weight its name says, whatever this is.
    /// </summary>
    /// <exception cref="ArgumentException">The value is the default one, which is no weight.</exception>
    public PdfFontWeight Weight
    {
        get;
        init => field = value.Value != 0 ? value : throw new ArgumentException("The value is the default one, which is no weight.", nameof(Weight));
    } = PdfFontWeight.Regular;

    /// <summary>
    /// Gets how wide the face taken in the font's families is; <see cref="PdfFontWidth.Normal"/> by default. A standard font has the width
    /// it has, whatever this is.
    /// </summary>
    /// <exception cref="ArgumentException">The value is the default one, which is no width.</exception>
    public PdfFontWidth Width
    {
        get;
        init => field = value.Value != 0 ? value : throw new ArgumentException("The value is the default one, which is no width.", nameof(Width));
    } = PdfFontWidth.Normal;

    /// <summary>
    /// Gets whether the face taken in the font's families leans; <see cref="PdfFontSlope.Upright"/> by default. A standard font leans where
    /// its name says it does, whatever this is.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfFontSlope"/>'s.</exception>
    public PdfFontSlope Slope
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Slope), value, "The value is not a slope.");
    }

    /// <summary>
    /// Gets a value indicating whether a weight or a slope the font's families have no face for is imitated, by thickening the regular
    /// letters or slanting the upright ones; true by default. When false, the nearest face is taken as it is.
    /// </summary>
    public bool SynthesizeStyles { get; init; } = true;

    /// <summary>Gets the size of the letters, in points; 12 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not above 0, or no reader holds it.</exception>
    public double Size
    {
        get;
        init => field = ContentNumber.IsWritable(value) && !ContentNumber.IsWrittenZero(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Size), value, "A text's size is above 0.");
    } = 12;

    /// <summary>Gets the color of the letters; <see cref="PdfColor.Black"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfColor Color
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = PdfColor.Black;

    /// <summary>Gets how the letters are painted; <see cref="PdfTextPainting.Filled"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfTextPainting"/>'s.</exception>
    public PdfTextPainting Painting
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Painting), value, "The value is not a way to paint text.");
    }

    /// <summary>Gets the room added after each character, in points, less than none to tighten the text; 0 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is no finite number a reader holds.</exception>
    public double CharacterSpacing
    {
        get;
        init => field = ContentNumber.IsWritable(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(CharacterSpacing), value, "The spacing is no finite number a reader holds.");
    }

    /// <summary>Gets the room added after each space, in points, less than none to tighten the text; 0 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is no finite number a reader holds.</exception>
    public double WordSpacing
    {
        get;
        init => field = ContentNumber.IsWritable(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(WordSpacing), value, "The spacing is no finite number a reader holds.");
    }

    /// <summary>Gets how wide the letters are drawn, as a percentage of their width, the spacing included; 100 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not above 0, or no reader holds it.</exception>
    public double HorizontalScale
    {
        get;
        init => field = ContentNumber.IsWritable(value) && !ContentNumber.IsWrittenZero(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(HorizontalScale), value, "A scale is a percentage above 0.");
    } = 100;

    /// <summary>
    /// Gets the language of the text, as an IETF BCP 47 tag such as <c>fr-FR</c>, which a screen reader says it in; null, not said, by
    /// default.
    /// </summary>
    /// <exception cref="ArgumentException">The value is not made of letters and digits in groups of one to eight, separated by hyphens.</exception>
    public string? Language
    {
        get;
        init => field = value is null || IsTag(value)
            ? value
            : throw new ArgumentException("A language is a BCP 47 tag, such as en or fr-FR.", nameof(Language));
    }

    /// <summary>Gives a builder that starts from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static PdfTextStyleBuilder CreateBuilder() => new(Default);

    /// <summary>Gives a builder that starts from this style, which stays as it is.</summary>
    /// <returns>The builder.</returns>
    public PdfTextStyleBuilder ToBuilder() => new(this);

    private static bool IsTag(string value)
    {
        var length = 0;

        foreach (var character in value)
        {
            length = char.IsAsciiLetterOrDigit(character) ? length + 1 : character == '-' && length > 0 ? 0 : int.MaxValue;

            if (length > 8)
            {
                return false;
            }
        }

        return length > 0;
    }
}
