namespace AdCodicem.Pdf.TestSupport;

/// <summary>An outline item as a reader lists it: its title, its depth under the outline's root, the page it opens.</summary>
/// <param name="Title">The item's title, as text.</param>
/// <param name="Depth">0 for a top-level item.</param>
/// <param name="Page">The index of the page the item opens; <see langword="null"/> when it opens none.</param>
public readonly record struct NavigationBookmark(string Title, int Depth, int? Page);
