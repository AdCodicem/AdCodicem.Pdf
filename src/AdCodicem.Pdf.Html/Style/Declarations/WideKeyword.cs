namespace AdCodicem.Pdf.Html.Style;

/// <summary>The keywords every property takes (CSS Cascade 5, section 7.3).</summary>
internal enum WideKeyword
{
    /// <summary>The initial value.</summary>
    Initial,

    /// <summary>The parent's value.</summary>
    Inherit,

    /// <summary>The parent's value where the property is inherited, and the initial one where it is not.</summary>
    Unset,

    /// <summary>What there would be without the declarations of this origin.</summary>
    Revert,

    /// <summary>What there would be without the declarations of this layer.</summary>
    RevertLayer,
}
