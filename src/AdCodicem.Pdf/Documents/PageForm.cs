using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>A page written as a form XObject (<see cref="PageForms"/>): drawn as it is, it shows the page upright, its lower-left corner at the origin.</summary>
/// <param name="Target">The form in the output; null where the page has no content, and nothing is to be drawn.</param>
/// <param name="Width">The width of the page as its reader sees it, in points.</param>
/// <param name="Height">Its height.</param>
/// <param name="Matrix">What takes the page's default user space to the form as drawn: where its annotations and destinations lie.</param>
internal readonly record struct PageForm(PdfFormReference? Target, double Width, double Height, ContentMatrix Matrix);
