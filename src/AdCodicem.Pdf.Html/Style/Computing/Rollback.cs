namespace AdCodicem.Pdf.Html.Style;

/// <summary>What <c>revert</c> and <c>revert-layer</c> go back from, for one property of one element (CSS Cascade 5, sections 7.3.4 and 7.3.5).</summary>
/// <param name="From">The first place of the cascade that is left out, with all those after it.</param>
/// <remarks>
/// What is looked at goes from the strongest declaration to the weakest, so that one place tells all that is left out. The rules without importance of the layers
/// after that of an important declaration are between its normal and its important levels; the important ones of the layers before it are stronger than it, and
/// have been looked at.
/// </remarks>
internal readonly record struct Rollback(CascadeLevel From)
{
    /// <summary>Goes back from a declaration.</summary>
    /// <param name="keyword">Which of the two it says.</param>
    /// <param name="level">Where it is in the cascade.</param>
    /// <returns>What is left out.</returns>
    internal static Rollback Of(WideKeyword keyword, CascadeLevel level) => new(keyword == WideKeyword.Revert ? new CascadeLevel(CascadeOrigin.Author, int.MinValue) : level);

    /// <summary>Gives whether a declaration is still in the cascade.</summary>
    /// <param name="level">Where it is.</param>
    /// <returns>Whether it is.</returns>
    internal bool Keeps(CascadeLevel level) => level.Origin < From.Origin || (level.Origin == From.Origin && level.Layer < From.Layer);

    /// <summary>Gives whether a keyword goes back in the cascade, rather than giving a value.</summary>
    /// <param name="keyword">The keyword.</param>
    /// <param name="level">Where its declaration is.</param>
    /// <returns>Whether it does: what the engine's own stylesheet reverts to is what nothing declares.</returns>
    internal static bool Is(WideKeyword keyword, CascadeLevel level) => keyword == WideKeyword.RevertLayer || (keyword == WideKeyword.Revert && level.Origin == CascadeOrigin.Author);
}
