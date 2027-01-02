namespace AdCodicem.Pdf.Html.Style;

/// <summary>Where a declaration is in the cascade, its importance aside (CSS Cascade 5, section 6).</summary>
/// <param name="Origin">Whose it is.</param>
/// <param name="Layer">Which of the origin's layers it is in, its rank; what is in no layer has one too, after them, and so have <c>style</c> attributes.</param>
internal readonly record struct CascadeLevel(CascadeOrigin Origin, int Layer);

/// <summary>Whose a declaration is, from the weakest without importance to the strongest, those of a user aside: a document that is rendered has none.</summary>
internal enum CascadeOrigin
{
    /// <summary>The engine's own stylesheet.</summary>
    UserAgent,

    /// <summary>The document's and the options'.</summary>
    Author,
}

/// <summary>A declaration that applies to an element.</summary>
/// <param name="Declaration">The declaration.</param>
/// <param name="Level">Where it is in the cascade.</param>
internal readonly record struct CascadedDeclaration(StyleDeclaration Declaration, CascadeLevel Level);
