using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// A font the census found: an object of its own, by its identifier, or a dictionary written in a resource dictionary, by
/// the object that holds that dictionary, where it holds it, and its key.
/// </summary>
/// <param name="Id">The font's identifier, when it is an object of its own.</param>
/// <param name="Holder">The number of the object that holds the resource dictionary a written font is in; 0 otherwise.</param>
/// <param name="Kind">Where the holder holds that dictionary; <see cref="FontHolder.None"/> for a font that is an object.</param>
/// <param name="Key">The written font's key in the dictionary's <c>/Font</c>; null for a font that is an object.</param>
internal readonly record struct FontEntry(PdfObjectId Id, int Holder, FontHolder Kind, PdfName? Key = null)
{
    /// <summary>Gets a value indicating whether the font is written in a resource dictionary rather than an object of its own.</summary>
    public bool IsWritten => Kind != FontHolder.None;
}
