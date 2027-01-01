using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>Gives the styles of a document, asked in its order: an element, its <c>::before</c>, what it holds, its <c>::after</c>.</summary>
internal interface IBoxStyles
{
    /// <summary>Gives the style of an element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="parent">The style of its parent; null for the root.</param>
    /// <returns>The style.</returns>
    ComputedStyle StyleOf(IElement element, ComputedStyle? parent);

    /// <summary>Gives the style of a part of an element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="part">The part.</param>
    /// <param name="own">The style of the element.</param>
    /// <returns>The style, or null where no rule is of that part.</returns>
    ComputedStyle? StyleOf(IElement element, CssPseudoElement part, ComputedStyle own);

    /// <summary>Gives the style of a block of no element: what is inherited, and <c>display: block</c>.</summary>
    /// <param name="parent">The style of the box it is in.</param>
    /// <returns>The style.</returns>
    ComputedStyle AnonymousIn(ComputedStyle parent);
}
