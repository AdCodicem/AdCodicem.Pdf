namespace AdCodicem.Pdf.Html;

/// <summary>
/// A place the resources of documents may come from: a folder (<see cref="HtmlFolderPlace"/>), an assembly (<see cref="HtmlEmbeddedPlace"/>) or a resolver
/// of the application's own (<see cref="HtmlResolverPlace"/>).
/// </summary>
/// <remarks>Later milestones add places: a caller that switches on them expects new cases until the first stable release.</remarks>
public closed record HtmlResourcePlace;
