namespace AdCodicem.Pdf.Documents;

/// <summary>Where one part of a document made of parts goes, and which part its document was first given as.</summary>
/// <param name="Origin">The first part whose document is this part's, counted from 0 (<see cref="CatalogSource.Origin"/>).</param>
/// <param name="Pages">The pages of the document the part gives, counted from 0, in the order they are written.</param>
/// <param name="FirstPage">The rank of the part's first page among those the parts give, from 0: its page of the output where they follow one another.</param>
internal readonly record struct CatalogLayout(int Origin, int[] Pages, int FirstPage);
