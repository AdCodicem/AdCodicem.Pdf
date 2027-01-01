namespace AdCodicem.Pdf.Html.Css;

/// <summary>The kinds of item a stylesheet and a block have.</summary>
internal enum CssNodeKind : byte
{
    /// <summary>A rule that starts with a name after an at sign: <c>@media print { … }</c>, <c>@import "a.css";</c>.</summary>
    AtRule,

    /// <summary>A rule that starts with anything else, its prelude a selector in most places: <c>p { … }</c>.</summary>
    QualifiedRule,

    /// <summary>A name and a value: <c>color: red</c>.</summary>
    Declaration,
}
