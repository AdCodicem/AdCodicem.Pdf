namespace AdCodicem.Pdf.Html.Css;

/// <summary>What one simple selector asks of an element (Selectors 4).</summary>
internal enum CssSimpleKind : byte
{
    /// <summary>Nothing: the element is never in a state print does not have, as <c>:hover</c>, or is none there is.</summary>
    Never,

    /// <summary>It has a name: <c>p</c>.</summary>
    Type,

    /// <summary>It is in a namespace: <c>svg|*</c>.</summary>
    Namespace,

    /// <summary>It has an id: <c>#total</c>.</summary>
    Id,

    /// <summary>It has a class: <c>.total</c>.</summary>
    Class,

    /// <summary>It has an attribute, which has a value: <c>[type=text]</c>.</summary>
    Attribute,

    /// <summary>It is the document's: <c>:root</c>.</summary>
    Root,

    /// <summary>It has no element and no text: <c>:empty</c>.</summary>
    Empty,

    /// <summary>It has a place among its parent's elements: <c>:nth-child()</c>, <c>:first-child</c>.</summary>
    NthChild,

    /// <summary>It has a place among its parent's elements, from the last: <c>:nth-last-child()</c>.</summary>
    NthLastChild,

    /// <summary>It has a place among its parent's elements of its name: <c>:nth-of-type()</c>.</summary>
    NthOfType,

    /// <summary>It has a place among its parent's elements of its name, from the last: <c>:nth-last-of-type()</c>.</summary>
    NthLastOfType,

    /// <summary>A selector of a list matches it: <c>:is()</c>, <c>:where()</c>.</summary>
    Is,

    /// <summary>No selector of a list matches it: <c>:not()</c>.</summary>
    Not,

    /// <summary>A selector of a list matches an element seen from it: <c>:has()</c>.</summary>
    Has,

    /// <summary>It is in a language: <c>:lang()</c>.</summary>
    Language,

    /// <summary>Its text runs in a direction: <c>:dir()</c>.</summary>
    Direction,

    /// <summary>It is in a state its attributes give it: <c>:checked</c>, <c>:link</c>.</summary>
    State,
}
