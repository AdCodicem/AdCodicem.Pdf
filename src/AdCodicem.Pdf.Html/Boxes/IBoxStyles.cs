using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>Gives the styles of a document, and the languages its selectors read, asked in its order: an element, its <c>::marker</c>, its <c>::before</c>, what it holds, its <c>::after</c>.</summary>
internal interface IBoxStyles
{
    /// <summary>Gives the style of an element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="parent">The style of its parent; null for the root.</param>
    /// <returns>The style.</returns>
    ComputedStyle StyleOf(IElement element, ComputedStyle? parent);

    /// <summary>Gives the language of an element, its own or the one it inherits (HTML Standard, 3.2.6.2).</summary>
    /// <param name="element">The element, asked before its style is.</param>
    /// <returns>The language as it is written; empty where it is not known.</returns>
    string LanguageOf(IElement element);

    /// <summary>Gives the style of a part of an element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="part">The part.</param>
    /// <param name="own">The style of the element; for the marker of a part, that of the part.</param>
    /// <returns>The style, or null where no rule is of that part. That of a marker has only what applies to one (CSS Pseudo-Elements 4, section 4.3).</returns>
    ComputedStyle? StyleOf(IElement element, CssPseudoElement part, ComputedStyle own);

    /// <summary>Gives the style of a block of no element: what is inherited, and <c>display: block</c>.</summary>
    /// <param name="parent">The style of the box it is in.</param>
    /// <returns>The style.</returns>
    ComputedStyle AnonymousIn(ComputedStyle parent);
}
