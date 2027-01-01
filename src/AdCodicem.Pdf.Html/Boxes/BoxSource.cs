using AdCodicem.Pdf.Html.Css;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>What a box is of: what is said of it is said there, and its tag will be.</summary>
/// <param name="Element">The element; for a box no element has (an anonymous one), that of the box it is in.</param>
/// <param name="Language">The language of the element, which its letters are shaped and its words are cut by; empty where it is not known.</param>
/// <param name="Part">The part of it, where it is not the element itself.</param>
internal readonly record struct BoxSource(IElement Element, string Language, CssPseudoElement Part = CssPseudoElement.None);
