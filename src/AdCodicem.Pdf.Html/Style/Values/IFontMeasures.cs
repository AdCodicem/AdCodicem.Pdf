namespace AdCodicem.Pdf.Html.Style;

/// <summary>Gives the measures of the font a style asks for, where a unit or a line height depends on them.</summary>
internal interface IFontMeasures
{
    /// <summary>Gives the measures of a font.</summary>
    /// <param name="font">What is asked of it: its families, its weight, its style and its width.</param>
    /// <returns>Its measures, for a font size of one.</returns>
    FontRatios RatiosOf(FontGroup font);
}
