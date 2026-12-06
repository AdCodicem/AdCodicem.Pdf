using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// Gives the references an object is written with their numbers in the file being written: what a full rewrite renumbers
/// as it writes (M03, *Full rewrite*).
/// </summary>
internal interface IPdfReferenceMap
{
    /// <summary>
    /// Gives <paramref name="reference"/>, as the document being written names it, its identifier in the file being
    /// written, reserving one the first time.
    /// </summary>
    /// <returns>False for a reference to nothing, which is written as <c>null</c>, or left out of a dictionary.</returns>
    /// <exception cref="Diagnostics.PdfWriteException">The reference resolves through another source than the document's.</exception>
    bool TryMap(PdfReference reference, out PdfObjectId mapped);

    /// <summary>
    /// Gives a stream met as a direct value — which only an invalid file holds, an array's element or a dictionary's
    /// entry (#613) — the identifier of the indirect object it is written as, the reference to which takes its place.
    /// </summary>
    /// <remarks>
    /// A stream whose dictionary is the caller's, met again, is given the same identifier, so that one that holds itself
    /// ends; one whose dictionary was read from a file is given a new one each time it is met, as a direct value is written
    /// once for each place it stands.
    /// </remarks>
    PdfObjectId MapStream(PdfStream stream);
}
