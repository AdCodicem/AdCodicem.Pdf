namespace AdCodicem.Pdf.Html.Css;

/// <summary>One selector of a list, its compounds from left to right.</summary>
/// <remarks>Two characters of a stylesheet may make one, and it is the heaviest of what they make: it has the indexes of what others have, and no copy.</remarks>
internal readonly struct CssSelector
{
    /// <summary>Gets the index of its first compound.</summary>
    internal required int Start { get; init; }

    /// <summary>Gets how many compounds it has: one or more.</summary>
    internal required int Count { get; init; }

    /// <summary>Gets how specific it is.</summary>
    internal required CssSpecificity Specificity { get; init; }

    /// <summary>Gets the part of the element it is of.</summary>
    internal required CssPseudoElement PseudoElement { get; init; }

    /// <summary>
    /// Gets the index of what is remembered of it, where it is relative — an argument of <c>:has()</c>, whose first compound's combinator
    /// is from the element <c>:has()</c> is asked of —, and -1 where it is not.
    /// </summary>
    internal required int Memory { get; init; }

    /// <summary>Gets the marks an element's ancestors have where it can match (<see cref="CssAncestors"/>).</summary>
    internal required CssAncestors Ancestors { get; init; }

    /// <summary>Gets the marks an element's ancestors have where one of them is matched by it: those of <see cref="Ancestors"/>, and its own.</summary>
    internal required CssAncestors Marks { get; init; }

    /// <summary>
    /// Gets the index of the simple selector it is found by (<see cref="CssSelectors.KeyOf"/>), one of its last compound or that of the only selector of a list
    /// in it, and -1 where there is none.
    /// </summary>
    internal required int Key { get; init; }

    /// <summary>Gets the number of what its text was taken from (<see cref="CssSelectors.PositionOf"/>).</summary>
    internal required int Source { get; init; }

    /// <summary>Gets the line its text starts at, from 1.</summary>
    internal required int Line { get; init; }

    /// <summary>Gets the column its text starts at, from 1.</summary>
    internal required int Column { get; init; }
}
