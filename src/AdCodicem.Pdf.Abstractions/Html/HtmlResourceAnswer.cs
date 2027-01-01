namespace AdCodicem.Pdf.Html;

/// <summary>
/// What an <see cref="IHtmlResourceResolver"/> answers: the resource (<see cref="HtmlResourceContent"/>), or why it does not give it — it refuses it
/// (<see cref="HtmlResourceRefused"/>), has none (<see cref="HtmlResourceMissing"/>), or could not get it (<see cref="HtmlResourceFailed"/>).
/// </summary>
/// <remarks>
/// <see cref="HtmlResourceMissing"/> lets the next place allowed answer; the others end the search. The default of the type is no answer, and is taken as
/// <see cref="HtmlResourceFailed"/>.
/// </remarks>
public union HtmlResourceAnswer(HtmlResourceContent, HtmlResourceRefused, HtmlResourceMissing, HtmlResourceFailed);
