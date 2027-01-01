namespace AdCodicem.Pdf.Html.Resources;

/// <summary>
/// What a place answers when asked for a resource: what an <see cref="HtmlResourceAnswer"/> says, or that addresses of that kind are not its own
/// (<see cref="ResourceElsewhere"/>), which lets the next place answer without the resource being missing.
/// </summary>
internal union PlaceAnswer(HtmlResourceContent, HtmlResourceRefused, HtmlResourceMissing, HtmlResourceFailed, ResourceElsewhere);
