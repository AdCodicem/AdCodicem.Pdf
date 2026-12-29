using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>A blank page to insert in a document.</summary>
/// <param name="Index">The page it goes before, counted before any is inserted; the number of pages to go after the last.</param>
/// <param name="Size">Its media box, in units of <paramref name="UserUnit"/>.</param>
/// <param name="UserUnit">Its unit, in points.</param>
internal readonly record struct BlankPage(int Index, PdfRectangle Size, double UserUnit);
