namespace AdCodicem.Pdf.Html;

/// <summary>
/// What became of a resource a document asked for: it came (<see cref="HtmlResourceLoaded"/>), or was refused (<see cref="HtmlResourceRefused"/>), found
/// nowhere (<see cref="HtmlResourceMissing"/>), or could not be got (<see cref="HtmlResourceFailed"/>).
/// </summary>
public union HtmlResourceOutcome(HtmlResourceLoaded, HtmlResourceRefused, HtmlResourceMissing, HtmlResourceFailed);
