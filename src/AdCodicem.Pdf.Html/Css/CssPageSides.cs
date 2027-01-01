namespace AdCodicem.Pdf.Html.Css;

/// <summary>What <c>@page</c> asks of a page.</summary>
[Flags]
internal enum CssPageSides
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>It is the document's first: <c>:first</c>.</summary>
    First = 1 << 0,

    /// <summary>It is on the left of a spread: <c>:left</c>.</summary>
    Left = 1 << 1,

    /// <summary>It is on the right of a spread: <c>:right</c>.</summary>
    Right = 1 << 2,

    /// <summary>A break left it empty: <c>:blank</c>.</summary>
    Blank = 1 << 3,
}
