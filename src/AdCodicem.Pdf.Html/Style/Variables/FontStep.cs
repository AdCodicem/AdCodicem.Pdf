namespace AdCodicem.Pdf.Html.Style;

/// <summary>What is known of an element's font, in the order it is worked out.</summary>
internal enum FontStep
{
    /// <summary>Nothing: what is in no unit of the element's own font needs no more.</summary>
    Nothing,

    /// <summary>Its size, which <c>em</c> is.</summary>
    Size,

    /// <summary>Its face, which <c>ex</c>, <c>ch</c>, <c>cap</c> and <c>ic</c> are measured in.</summary>
    Face,

    /// <summary>The height of its lines, which <c>lh</c> is.</summary>
    LineHeight,
}
