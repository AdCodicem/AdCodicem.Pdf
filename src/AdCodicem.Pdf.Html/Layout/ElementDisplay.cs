namespace AdCodicem.Pdf.Html.Layout;

/// <summary>How an element takes part in the layout.</summary>
/// <remarks>A stand-in for what each value of CSS's <c>display</c> asks for, until there are boxes.</remarks>
internal enum ElementDisplay
{
    /// <summary>In the line, with the text around it.</summary>
    Inline,

    /// <summary>On lines of its own.</summary>
    Block,

    /// <summary>Not shown, nor what it holds.</summary>
    None,
}
