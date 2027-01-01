namespace AdCodicem.Pdf.Html.Style;

/// <summary>What a number of a calculation counts: a canonical unit, a share, or one of <see cref="LengthUnit"/>, after them in the same order.</summary>
internal enum MathUnit : byte
{
    /// <summary>Nothing.</summary>
    Number,

    /// <summary>Hundredths of what the property says.</summary>
    Percent,

    /// <summary>CSS pixels.</summary>
    Pixels,

    /// <summary>Degrees.</summary>
    Degrees,

    /// <summary>Seconds.</summary>
    Seconds,

    /// <summary>Dots for a CSS pixel.</summary>
    Dots,

    /// <summary>The first of the lengths that depend on a font or on the page, <see cref="LengthUnit.Em"/>.</summary>
    FirstRelative,
}
