using System.Globalization;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Content;

/// <summary>A font chosen among those registered, by its family, its weight, its width and its slope: a case of <see cref="PdfTextFont"/>.</summary>
public sealed record PdfFamilyTextFont : PdfTextFont
{
    private readonly PdfFontFamily[] _families;

    /// <summary>Names the families, which it copies.</summary>
    /// <param name="families">The families, the preferred one first, generic ones included.</param>
    /// <exception cref="ArgumentException">No family is given, or one is the default value.</exception>
    public PdfFamilyTextFont(params ReadOnlySpan<PdfFontFamily> families)
    {
        if (families.IsEmpty)
        {
            throw new ArgumentException("A text's font names one family at least.", nameof(families));
        }

        foreach (var family in families)
        {
            if (family.Value.Length == 0)
            {
                throw new ArgumentException("A family is the default value, which names none.", nameof(families));
            }
        }

        _families = families.ToArray();
    }

    /// <summary>Gets the families, the preferred one first.</summary>
    public IReadOnlyList<PdfFontFamily> Families => Array.AsReadOnly(_families);

    /// <summary>Gets how heavy the face taken in the families is; <see cref="PdfFontWeight.Regular"/> by default.</summary>
    /// <exception cref="ArgumentException">The value is the default one, which is no weight.</exception>
    public PdfFontWeight Weight
    {
        get;
        init => field = value.Value != 0 ? value : throw new ArgumentException("The value is the default one, which is no weight.", nameof(Weight));
    } = PdfFontWeight.Regular;

    /// <summary>Gets how wide the face taken in the families is; <see cref="PdfFontWidth.Normal"/> by default.</summary>
    /// <exception cref="ArgumentException">The value is the default one, which is no width.</exception>
    public PdfFontWidth Width
    {
        get;
        init => field = value.Value != 0 ? value : throw new ArgumentException("The value is the default one, which is no width.", nameof(Width));
    } = PdfFontWidth.Normal;

    /// <summary>Gets whether the face taken in the families leans; <see cref="PdfFontSlope.Upright"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfFontSlope"/>'s.</exception>
    public PdfFontSlope Slope
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Slope), value, "The value is not a slope.");
    }

    /// <summary>
    /// Gets a value indicating whether a weight or a slope the families have no face for is imitated, by thickening the regular
    /// letters or slanting the upright ones; true by default. When false, the nearest face is taken as it is.
    /// </summary>
    public bool SynthesizeStyles { get; init; } = true;

    /// <summary>Determines whether two fonts name the same families in the same order, and ask for the same face of them.</summary>
    /// <param name="other">The other font.</param>
    /// <returns>Whether they do.</returns>
    public bool Equals(PdfFamilyTextFont? other) => other is not null
        && _families.AsSpan().SequenceEqual(other._families)
        && (Weight, Width, Slope, SynthesizeStyles) == (other.Weight, other.Width, other.Slope, other.SynthesizeStyles);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);

        foreach (var family in _families)
        {
            hash.Add(family);
        }

        hash.Add(Weight);
        hash.Add(Width);
        hash.Add(Slope);
        hash.Add(SynthesizeStyles);
        return hash.ToHashCode();
    }

    /// <summary>Gives the font that asks <paramref name="families"/> for the face this asks its own for.</summary>
    internal PdfFamilyTextFont Among(ReadOnlySpan<PdfFontFamily> families) =>
        new(families) { Weight = Weight, Width = Width, Slope = Slope, SynthesizeStyles = SynthesizeStyles };

    /// <summary>Gives the families' names, separated by commas, then the face asked of them.</summary>
    /// <returns>The text, such as <c>Inter, serif (weight 700, width 100, Italic, synthesized)</c>.</returns>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"{string.Join(", ", _families)} (weight {Weight}, width {Width}, {Slope}, {(SynthesizeStyles ? "synthesized" : "not synthesized")})");
}
