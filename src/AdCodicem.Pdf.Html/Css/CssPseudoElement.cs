namespace AdCodicem.Pdf.Html.Css;

/// <summary>The part of an element a selector is of (Selectors 4, section 3.6).</summary>
internal enum CssPseudoElement : byte
{
    /// <summary>The element itself.</summary>
    None,

    /// <summary><c>::before</c>.</summary>
    Before,

    /// <summary><c>::after</c>.</summary>
    After,

    /// <summary><c>::marker</c>.</summary>
    Marker,

    /// <summary><c>::before::marker</c>, where <c>::before</c> is a list item.</summary>
    BeforeMarker,

    /// <summary><c>::after::marker</c>, where <c>::after</c> is a list item.</summary>
    AfterMarker,

    /// <summary><c>::first-line</c>.</summary>
    FirstLine,

    /// <summary><c>::first-letter</c>.</summary>
    FirstLetter,

    /// <summary><c>::placeholder</c>.</summary>
    Placeholder,

    /// <summary><c>::footnote-call</c> (CSS GCPM 3).</summary>
    FootnoteCall,

    /// <summary><c>::footnote-marker</c> (CSS GCPM 3).</summary>
    FootnoteMarker,

    /// <summary>One of a screen, or one this engine does not support: a selector of it matches nothing.</summary>
    Never,
}
