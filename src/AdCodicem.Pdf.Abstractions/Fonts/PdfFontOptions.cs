namespace AdCodicem.Pdf.Fonts;

/// <summary>What an application says of a font it registers, in place of what the font says of itself.</summary>
/// <remarks>
/// Said of a collection, it holds for each of its faces. It changes what the font answers to, not what it draws.
/// </remarks>
public sealed record PdfFontOptions
{
    /// <summary>Gets the options of a font registered as it describes itself.</summary>
    public static PdfFontOptions Default { get; } = new();

    /// <summary>Gets the one family the font answers to; null, the default, for every name it gives its family.</summary>
    /// <exception cref="ArgumentException">The value is the default one, which names no family.</exception>
    public PdfFontFamily? Family
    {
        get;
        init => field = value is not { Value.Length: 0 } ? value : throw new ArgumentException("The family is the default value, which names none.", nameof(Family));
    }

    /// <summary>Gets how heavy the font is; null, the default, for what it says.</summary>
    /// <exception cref="ArgumentException">The value is the default one, which is no weight.</exception>
    public PdfFontWeight? Weight
    {
        get;
        init => field = value is not { Value: 0 } ? value : throw new ArgumentException("The value is the default one, which is no weight.", nameof(Weight));
    }

    /// <summary>Gets how wide the font is; null, the default, for what it says.</summary>
    /// <exception cref="ArgumentException">The value is the default one, which is no width.</exception>
    public PdfFontWidth? Width
    {
        get;
        init => field = value is not { Value: 0 } ? value : throw new ArgumentException("The value is the default one, which is no width.", nameof(Width));
    }

    /// <summary>Gets whether the font leans; null, the default, for what it says.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfFontSlope"/>'s.</exception>
    public PdfFontSlope? Slope
    {
        get;
        init => field = value is null || Enum.IsDefined(value.Value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Slope), value, "The value is not a slope.");
    }

    /// <summary>Gives a builder that starts from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static PdfFontOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfFontOptionsBuilder ToBuilder() => new(this);
}
