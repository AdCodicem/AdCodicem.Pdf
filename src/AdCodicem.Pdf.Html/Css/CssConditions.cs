namespace AdCodicem.Pdf.Html.Css;

/// <summary>What answers the conditions of a render's stylesheets.</summary>
/// <param name="Media">Answers <c>@media</c>.</param>
/// <param name="Support">Answers <c>@supports</c>.</param>
internal sealed record CssConditions(CssMediaQueries Media, ICssSupport Support);
