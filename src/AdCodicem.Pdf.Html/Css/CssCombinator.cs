namespace AdCodicem.Pdf.Html.Css;

/// <summary>Where an element is from the one the selector on the left matches.</summary>
internal enum CssCombinator : byte
{
    /// <summary>In it, at any depth: a space.</summary>
    Descendant,

    /// <summary>In it, and in no other element in it: <c>&gt;</c>.</summary>
    Child,

    /// <summary>After it, of the same parent and with no element between: <c>+</c>.</summary>
    NextSibling,

    /// <summary>After it, of the same parent: <c>~</c>.</summary>
    LaterSibling,
}
