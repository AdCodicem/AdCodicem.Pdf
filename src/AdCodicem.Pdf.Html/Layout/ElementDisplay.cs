namespace AdCodicem.Pdf.Html.Layout;

/// <summary>How an element takes part in the layout, as far as its name says.</summary>
/// <remarks>A stand-in for CSS's <c>display</c>, which takes its place with the cascade and the default stylesheet.</remarks>
internal enum ElementDisplay
{
    /// <summary>In the line, with the text around it.</summary>
    Inline,

    /// <summary>On lines of its own.</summary>
    Block,

    /// <summary>Not shown, nor what it holds.</summary>
    None,
}
