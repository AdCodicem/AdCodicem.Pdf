namespace AdCodicem.Pdf.Html.Css;

/// <summary>What a list of selectors is of, which says what it may have (Selectors 4, sections 3.9, 4 and 13.3).</summary>
internal enum CssListKind
{
    /// <summary>A rule's.</summary>
    Rule,

    /// <summary>That of a rule nested in another, whose selectors may start with a combinator (CSS Nesting 1, section 3.1).</summary>
    Nested,

    /// <summary>That of <c>:is()</c> and <c>:where()</c>, which drop what does not read, and may be empty.</summary>
    Forgiving,

    /// <summary>That of <c>:not()</c>.</summary>
    Negated,

    /// <summary>That of <c>:has()</c>, whose selectors may start with a combinator.</summary>
    Relative,

    /// <summary>That of <c>:nth-child()</c>.</summary>
    Real,
}
