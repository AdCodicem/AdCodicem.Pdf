namespace AdCodicem.Pdf.Html.Css;

/// <summary>One selector of a list, its compounds from left to right.</summary>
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
    /// Gets the simple selector with a name that fewest elements have, of those an element must match: one of its last compound, or that of the only selector
    /// of a list in it. It is one without a name where there is none.
    /// </summary>
    internal required CssSimpleSelector Key { get; init; }

    /// <summary>Gets where its text starts.</summary>
    internal required (CssSource Source, int Line, int Column) Position { get; init; }
}
