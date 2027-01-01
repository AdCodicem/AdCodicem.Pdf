namespace AdCodicem.Pdf.Html.Style;

/// <summary>The units of length that depend on a font or on the page (CSS Values 4, section 6.1).</summary>
internal enum LengthUnit : byte
{
    /// <summary>The element's font size.</summary>
    Em,

    /// <summary>The root element's font size.</summary>
    Rem,

    /// <summary>The height of an <c>x</c> in the element's font.</summary>
    Ex,

    /// <summary>The height of an <c>x</c> in the root element's font.</summary>
    Rex,

    /// <summary>The width of a <c>0</c> in the element's font.</summary>
    Ch,

    /// <summary>The width of a <c>0</c> in the root element's font.</summary>
    Rch,

    /// <summary>The height of a capital in the element's font.</summary>
    Cap,

    /// <summary>The height of a capital in the root element's font.</summary>
    Rcap,

    /// <summary>The width of an ideograph in the element's font.</summary>
    Ic,

    /// <summary>The width of an ideograph in the root element's font.</summary>
    Ric,

    /// <summary>The element's line height.</summary>
    Lh,

    /// <summary>The root element's line height.</summary>
    Rlh,

    /// <summary>A hundredth of the width of the first page's area.</summary>
    Vw,

    /// <summary>A hundredth of the height of the first page's area.</summary>
    Vh,

    /// <summary>A hundredth of the lesser of the two.</summary>
    Vmin,

    /// <summary>A hundredth of the greater of the two.</summary>
    Vmax,
}
