namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// A rule that defines something rather than styles elements — <c>@page</c>, <c>@font-face</c>, <c>@counter-style</c>, <c>@property</c>, <c>@namespace</c> —, whose
/// conditions hold.
/// </summary>
/// <param name="Tree">The stylesheet.</param>
/// <param name="Node">The index of the rule in it.</param>
/// <param name="Layer">Its layer.</param>
internal readonly record struct CssDescriptorRule(CssSyntaxTree Tree, int Node, CssLayer Layer);
