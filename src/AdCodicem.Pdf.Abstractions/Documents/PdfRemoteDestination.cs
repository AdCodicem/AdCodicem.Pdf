namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where another file opens: a page of it, counted in it, and how it is shown (<see cref="PdfDestination"/>), or the name of a
/// destination it gives (<see cref="string"/>). It holds null, as its default does, where the file opens as it does itself.
/// </summary>
public union PdfRemoteDestination(PdfDestination, string);
