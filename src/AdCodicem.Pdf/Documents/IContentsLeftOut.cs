using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The objects a repair's full rewrite writes without the references to nothing their array of content streams holds
/// (<see cref="PdfChangeSet.ContentsLeftOut"/>): pages of the tree whose finding the validation counted past its cap, and
/// arrays of content streams stored as objects of their own that such pages name (#859). Held by number, never as a copy:
/// the save reads each from the file as it comes to it.
/// </summary>
internal interface IContentsLeftOut
{
    /// <summary>Whether object <paramref name="number"/> is written without the references to nothing of its content array.</summary>
    bool Holds(int number);

    /// <summary>
    /// Gives <paramref name="value"/>, an object <see cref="Holds"/> holds as the file holds it, as the save writes it: a page
    /// with its <c>/Contents</c> array, or an array of content streams itself, without the references to nothing it held, in
    /// a new container; any other value as it is.
    /// </summary>
    PdfObject Written(PdfObject value);
}
