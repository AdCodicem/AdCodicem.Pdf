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
    /// Gives object <paramref name="id"/> of the document being written its identifier in the file being written, as
    /// <see cref="TryMap(PdfReference, out PdfObjectId)"/> gives a reference to it read from the document: a reference the
    /// serializer writes that no object holds (<see cref="PdfObjectSerializer.Continue"/>).
    /// </summary>
    /// <returns>False for an object the document lacks, which is written as <c>null</c>.</returns>
    bool TryMap(PdfObjectId id, out PdfObjectId mapped);

    /// <summary>
    /// Gives a reference to <paramref name="id"/>, which <see cref="TryMap(PdfReference, out PdfObjectId)"/> found names
    /// nothing, where it cannot be left out — an array's element, an object's value — the identifier of an indirect object
    /// whose value is null, the reference to which takes its place; default to write <c>null</c> there.
    /// </summary>
    /// <remarks>Why, the diagnostic <see cref="Diagnostics.PdfDiagnosticCode.WriteDanglingReference"/> says.</remarks>
    PdfObjectId MapNothing(PdfObjectId id);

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

    /// <summary>
    /// Gives the entries <paramref name="dictionary"/>, a dictionary written inside another, is written with in place of its
    /// own, as <see cref="PdfObjectSerializer.WriteDictionary"/> replaces the outermost dictionary's: each key given is left
    /// out where the dictionary has it, and written last with its value, a scalar, or not at all when the value is null.
    /// Null, the default, writes the dictionary as it is.
    /// </summary>
    /// <remarks>
    /// Asked once for each dictionary the serializer opens inside another, never for the outermost, whose replacements the
    /// caller gives: what the copy of a document's pages changes in a dictionary a part wrote direct (M06, #928, #939).
    /// </remarks>
    KeyValuePair<PdfName, PdfObject?>[]? Replacing(PdfDictionary dictionary) => null;
}
