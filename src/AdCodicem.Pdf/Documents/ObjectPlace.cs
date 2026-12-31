using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Where a dictionary or an array is written: in an object, a stream's dictionary for one, under the keys of the dictionaries written directly in it.</summary>
/// <param name="Holder">The object.</param>
/// <param name="Path">The keys.</param>
internal readonly record struct ObjectPlace(PdfObjectId Holder, PdfName[] Path)
{
    /// <summary>Gives the place of <paramref name="raw"/>, what the dictionary written here holds under <paramref name="key"/>.</summary>
    public ObjectPlace Below(PdfName key, PdfObject? raw) =>
        raw is PdfReference reference ? new ObjectPlace(reference.Id, []) : new ObjectPlace(Holder, [.. Path, key]);

    /// <summary>
    /// Gives the place of <paramref name="raw"/> as <see cref="Below"/> does, by the object its references end at, which tells it apart from others however it is named.
    /// </summary>
    public ObjectPlace EndBelow(PdfName key, PdfObject? raw) => raw is PdfReference reference ? new ObjectPlace(reference.Target(), []) : Below(key, raw);

    /// <summary>Gives the dictionary written here in <paramref name="holder"/>, that of its object; null where there is none.</summary>
    public PdfDictionary? In(PdfDictionary? holder)
    {
        foreach (var key in Path)
        {
            holder = holder.GetRaw(key) as PdfDictionary;
        }

        return holder;
    }

    /// <summary>Changes the dictionary written here, in a writable copy of its object recorded in the change set; nothing where there is none.</summary>
    /// <param name="document">The document.</param>
    /// <param name="change">The change.</param>
    /// <param name="keepsCopy">
    /// Whether a value an edit before this one recorded is copied as well, rather than changed in its place, so that <see cref="PdfDocument.RestoreChanges"/> gives it back as it was.
    /// </param>
    public void Edit(PdfDocument document, Action<PdfDictionary> change, bool keepsCopy = false)
    {
        var held = document.GetObject(Holder);

        if ((held as PdfStream)?.Dictionary is not { } holder)
        {
            if (held is not PdfDictionary dictionary)
            {
                return;
            }

            holder = dictionary;
        }

        var writable = keepsCopy || holder.IsReadOnly ? holder.Clone() : holder;

        if (In(writable) is not { } current)
        {
            return;
        }

        change(current);
        document.SetObject(Holder, held is PdfStream { Data: var data } ? new PdfStream(writable, data) : writable);
    }

    /// <summary>Changes the array that is the object of this place, in a writable copy recorded in the change set, as <see cref="Edit"/> does.</summary>
    /// <returns>False where the place names no such array, and nothing is changed.</returns>
    public bool EditArray(PdfDocument document, Action<PdfArray> change, bool keepsCopy = false)
    {
        if (Path.Length > 0 || document.GetObject(Holder) is not PdfArray own)
        {
            return false;
        }

        var copy = keepsCopy || own.IsReadOnly ? own.Clone() : own;
        change(copy);
        document.SetObject(Holder, copy);
        return true;
    }
}
