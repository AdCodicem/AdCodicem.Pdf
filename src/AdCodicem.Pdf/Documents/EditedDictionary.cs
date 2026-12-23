using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>What an object becomes under an edit: a copy of the dictionary it holds, made at the first change.</summary>
internal sealed class EditedDictionary
{
    private readonly PdfDictionary _held;

    private EditedDictionary(PdfDictionary held) => _held = held;

    /// <summary>Gets what is written; null where the object stays as it is.</summary>
    public PdfDictionary? Changed { get; private set; }

    /// <summary>Gives the edit of an object that holds <paramref name="held"/>, which is never changed: nothing is written where nothing changes.</summary>
    public static EditedDictionary Over(PdfDictionary held) => new(held);

    /// <summary>Gives the edit of a new object that starts as a copy of <paramref name="held"/>, written whatever changes.</summary>
    public static EditedDictionary CopyOf(PdfDictionary held) => new(held) { Changed = held.Clone() };

    /// <summary>Gives the edit of a new object, empty.</summary>
    public static EditedDictionary New() => CopyOf(new PdfDictionary(8));

    /// <summary>Gives the value of <paramref name="key"/>, unresolved; null for none.</summary>
    public PdfObject? Raw(PdfName key) => (Changed ?? _held).GetRaw(key);

    /// <summary>Tells whether the dictionary holds <paramref name="key"/>.</summary>
    public bool Holds(PdfName key) => Raw(key) is not null;

    /// <summary>Sets <paramref name="key"/>.</summary>
    public void Set(PdfName key, PdfObject value) => (Changed ??= _held.Clone()).Set(key, value);

    /// <summary>Takes <paramref name="key"/> out.</summary>
    public void Remove(PdfName key)
    {
        if (Holds(key))
        {
            _ = (Changed ??= _held.Clone()).Remove(key);
        }
    }
}
