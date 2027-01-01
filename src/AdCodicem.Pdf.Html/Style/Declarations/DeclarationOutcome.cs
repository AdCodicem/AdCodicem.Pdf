namespace AdCodicem.Pdf.Html.Style;

/// <summary>What became of a declaration.</summary>
internal enum DeclarationOutcome
{
    /// <summary>It was read.</summary>
    Read,

    /// <summary>It is right, and does nothing in print.</summary>
    WithoutEffect,

    /// <summary>The declared level has no such property.</summary>
    UnknownProperty,

    /// <summary>The property does not take such a value, in the declared level.</summary>
    InvalidValue,

    /// <summary>It is ignored, its property not taking its value, and as the property has no effect, nothing is lost.</summary>
    InvalidWithoutEffect,
}
