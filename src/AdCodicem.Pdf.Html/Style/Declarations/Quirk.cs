namespace AdCodicem.Pdf.Html.Style;

/// <summary>What a property takes in a document in quirks mode, and nowhere else.</summary>
internal enum Quirk
{
    /// <summary>Nothing more.</summary>
    None,

    /// <summary>A color in hexadecimal without its number sign (CSS Color 4, appendix B).</summary>
    Color,

    /// <summary>A length in pixels without its unit (CSS Values 4, appendix C).</summary>
    Length,

    /// <summary>The same, in <c>rect()</c> too, the one function that takes them.</summary>
    Side,
}

/// <summary>Gives the quirk of each property.</summary>
internal static class Quirks
{
    /// <summary>Gives the quirk of a property.</summary>
    /// <param name="property">Its name.</param>
    /// <returns>The quirk; none for a shorthand that is not named itself, such as <c>background</c>.</returns>
    internal static Quirk Of(string property) => property switch
    {
        "background-color" or "border-color" or "border-top-color" or "border-right-color" or "border-bottom-color" or "border-left-color" or "color" => Quirk.Color,
        "background-position" or "border-spacing" or "border-top-width" or "border-right-width" or "border-bottom-width" or "border-left-width" or "border-width"
            or "bottom" or "font-size" or "height" or "left" or "letter-spacing" or "margin-right" or "margin-left" or "margin-top" or "margin-bottom"
            or "margin" or "max-height" or "max-width" or "min-height" or "min-width" or "padding-top" or "padding-right" or "padding-bottom" or "padding-left"
            or "padding" or "right" or "text-indent" or "top" or "vertical-align" or "width" or "word-spacing" => Quirk.Length,
        "clip" => Quirk.Side,
        _ => Quirk.None,
    };
}
