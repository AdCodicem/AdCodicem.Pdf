namespace AdCodicem.Pdf.Html.Style;

/// <summary>What <c>revert</c> and <c>revert-layer</c> go back from, for one property of one element (CSS Cascade 5, sections 7.3.4 and 7.3.5).</summary>
internal sealed class Rollback
{
    private readonly HashSet<CascadeLevel> _layers = [];
    private bool _hasNoAuthor;

    /// <summary>Goes back from a declaration.</summary>
    /// <param name="keyword">Which of the two it says.</param>
    /// <param name="level">Where it is in the cascade.</param>
    internal void GoBack(WideKeyword keyword, CascadeLevel level)
    {
        if (keyword == WideKeyword.Revert)
        {
            _hasNoAuthor = true;
        }
        else
        {
            _layers.Add(level);
        }
    }

    /// <summary>Gives whether a declaration is still in the cascade.</summary>
    /// <param name="level">Where it is.</param>
    /// <returns>Whether it is.</returns>
    internal bool Keeps(CascadeLevel level) => !(_hasNoAuthor && level.Origin == CascadeOrigin.Author) && !_layers.Contains(level);

    /// <summary>Gives whether a keyword goes back in the cascade, rather than giving a value.</summary>
    /// <param name="keyword">The keyword.</param>
    /// <param name="level">Where its declaration is.</param>
    /// <returns>Whether it does: what the engine's own stylesheet reverts to is what nothing declares.</returns>
    internal static bool Is(WideKeyword keyword, CascadeLevel level) => keyword == WideKeyword.RevertLayer || (keyword == WideKeyword.Revert && level.Origin == CascadeOrigin.Author);
}
