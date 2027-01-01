namespace AdCodicem.Pdf.Html.Style;

/// <summary>How the value of a shorthand is shared out.</summary>
internal enum ShorthandExpansion
{
    /// <summary>One to four values, for the top, the right, the bottom and the left.</summary>
    Sides,

    /// <summary>One or two values.</summary>
    Pair,

    /// <summary>One to four values for the corners, and as many after a slash for their other radius.</summary>
    Corners,

    /// <summary>A value for each property, in any order, those after the first round being given the same.</summary>
    Repeated,

    /// <summary>A value for each property, in any order, each that is left out being its initial one.</summary>
    Parts,

    /// <summary><c>flex</c>, whose left out values are not the initial ones.</summary>
    Flex,

    /// <summary><c>font</c>.</summary>
    Font,

    /// <summary><c>font-variant</c>.</summary>
    FontVariant,

    /// <summary><c>font-synthesis</c>.</summary>
    FontSynthesis,

    /// <summary><c>list-style</c>, whose <c>none</c> is the type's and the image's.</summary>
    ListStyle,

    /// <summary><c>white-space</c>, four of whose values are names for two.</summary>
    WhiteSpace,

    /// <summary><c>background</c>, in layers.</summary>
    Background,

    /// <summary><c>grid</c> and <c>grid-template</c>.</summary>
    Grid,

    /// <summary>Lines between slashes, one left out being the name its opposite has.</summary>
    GridLines,

    /// <summary><c>page-break-before</c>, <c>-after</c> and <c>-inside</c>, whose <c>always</c> is <c>page</c>.</summary>
    PageBreak,

    /// <summary><c>all</c>, which takes the keywords of every property and no other value.</summary>
    All,
}
