namespace AdCodicem.Pdf.Content;

/// <summary>How a color painted mixes with the one behind it (ISO 32000-1, 11.3.5).</summary>
public enum PdfBlendMode
{
    /// <summary>The color painted, whatever is behind it.</summary>
    Normal,

    /// <summary>The product of both, never lighter than either: a highlighter's.</summary>
    Multiply,

    /// <summary>The complement of the product of the complements, never darker than either.</summary>
    Screen,

    /// <summary><see cref="Multiply"/> or <see cref="Screen"/>, as the color behind is dark or light.</summary>
    Overlay,

    /// <summary>The darker of both, component by component.</summary>
    Darken,

    /// <summary>The lighter of both, component by component.</summary>
    Lighten,

    /// <summary>The color behind, brightened to reflect the one painted.</summary>
    ColorDodge,

    /// <summary>The color behind, darkened to reflect the one painted.</summary>
    ColorBurn,

    /// <summary><see cref="Multiply"/> or <see cref="Screen"/>, as the color painted is dark or light.</summary>
    HardLight,

    /// <summary>The color behind darkened or lightened, as the color painted is dark or light.</summary>
    SoftLight,

    /// <summary>The darker of both taken from the lighter.</summary>
    Difference,

    /// <summary>As <see cref="Difference"/>, with less contrast.</summary>
    Exclusion,

    /// <summary>The hue of the color painted, with the saturation and the luminosity of the one behind.</summary>
    Hue,

    /// <summary>The saturation of the color painted, with the hue and the luminosity of the one behind.</summary>
    Saturation,

    /// <summary>The hue and the saturation of the color painted, with the luminosity of the one behind.</summary>
    Color,

    /// <summary>The luminosity of the color painted, with the hue and the saturation of the one behind.</summary>
    Luminosity,
}
