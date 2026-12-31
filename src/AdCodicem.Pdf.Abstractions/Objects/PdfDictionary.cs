using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace AdCodicem.Pdf.Objects;

/// <summary>Represents a PDF dictionary.</summary>
/// <remarks>
/// A dictionary read from a document is read-only (<see cref="IsReadOnly"/>, ADR 59): the reader's cache may let it go and
/// read it again, so an edit made in place would vanish. To change one, take a writable copy with <see cref="Clone"/> and
/// record it with <see cref="Documents.IPdfDocument.SetObject"/>. A dictionary built with a constructor is writable.
/// </remarks>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "The PDF specification calls this object a dictionary; renaming it would make every reader of the specification translate.")]
public sealed class PdfDictionary : PdfObject, IEnumerable<KeyValuePair<PdfName, PdfObject>>
{
    private readonly Dictionary<PdfName, PdfObject> _entries;

    /// <summary>Whether the dictionary is a document's trailer, which no object holds: its refusal names <see cref="Documents.IPdfDocument.SetInfo"/>.</summary>
    private readonly bool _isTrailer;

    /// <summary>Initializes an empty dictionary.</summary>
    public PdfDictionary() => _entries = [];

    /// <summary>Initializes an empty dictionary with room for <paramref name="capacity"/> entries.</summary>
    public PdfDictionary(int capacity) => _entries = new Dictionary<PdfName, PdfObject>(capacity);

    /// <summary>
    /// Initializes an empty dictionary, read-only to callers when <paramref name="readOnly"/> is set, and a trailer when
    /// <paramref name="isTrailer"/> is.
    /// </summary>
    private PdfDictionary(int capacity, bool readOnly, bool isTrailer = false)
    {
        _entries = new Dictionary<PdfName, PdfObject>(capacity);
        IsReadOnly = readOnly;
        _isTrailer = isTrailer;
    }

    /// <summary>
    /// Gets a value indicating whether the dictionary refuses a change: true for one read from a document, a trailer and a
    /// stream's dictionary included; false for one a caller built, or took from <see cref="Clone"/>.
    /// </summary>
    public bool IsReadOnly { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the file, the object, or what a limit lets be read of it, ends before the
    /// <c>&gt;&gt;</c> that closes the dictionary, as the parser that reads it says: it may lack entries.
    /// </summary>
    internal bool IsCut { get; set; }

    /// <summary>Gets the number of entries.</summary>
    public int Count => _entries.Count;

    /// <summary>Gets the keys of the dictionary.</summary>
    public Dictionary<PdfName, PdfObject>.KeyCollection Keys => _entries.Keys;

    /// <summary>Gets an entry, without resolving indirect references; null when the dictionary has none for the key.</summary>
    /// <remarks>
    /// Get-only, as <see cref="PdfArray"/>'s indexer is: an entry is changed through <see cref="Set"/> and removed through
    /// <see cref="Remove"/>, one way each (#191).
    /// </remarks>
    public PdfObject? this[PdfName key] => _entries.GetValueOrDefault(key);

    /// <summary>Tries to get an entry, without resolving indirect references.</summary>
    public bool TryGetValue(PdfName key, [MaybeNullWhen(false)] out PdfObject value) => _entries.TryGetValue(key, out value);

    /// <summary>Determines whether the dictionary contains <paramref name="key"/>.</summary>
    public bool ContainsKey(PdfName key) => _entries.ContainsKey(key);

    /// <summary>Sets an entry.</summary>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="key"/> or <paramref name="value"/> is null: an entry is removed through <see cref="Remove"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">The dictionary is read-only (<see cref="IsReadOnly"/>).</exception>
    public void Set(PdfName key, PdfObject value)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);
        ThrowIfReadOnly();
        _entries[key] = value;
    }

    /// <summary>Removes an entry.</summary>
    /// <exception cref="InvalidOperationException">The dictionary is read-only (<see cref="IsReadOnly"/>).</exception>
    public bool Remove(PdfName key)
    {
        ThrowIfReadOnly();
        return _entries.Remove(key);
    }

    /// <summary>
    /// Returns a writable copy of the dictionary's direct content: every entry, in its order, a dictionary or an array it
    /// holds directly copied in its turn, as deep as they nest, and every other value — a reference, a stream, a scalar —
    /// the same instance.
    /// </summary>
    /// <remarks>
    /// A reference stays a reference to the same object: the copy changes this object alone, not what it refers to. A
    /// container held twice is copied once, and held twice by the copy; one that holds itself — only a caller can build
    /// one — gives a copy that holds itself. A stream, which no valid file writes as a direct value, stays the same
    /// instance: to change one, build a <see cref="PdfStream"/> over a clone of its <see cref="PdfStream.Dictionary"/> and
    /// its <see cref="PdfStream.Data"/>.
    /// </remarks>
    public PdfDictionary Clone() => (PdfDictionary)PdfContainerCopier.Copy(this);

    /// <summary>Returns what <see cref="Clone"/> does, without the entry of <paramref name="key"/>, which is not copied: the caller sets another.</summary>
    internal PdfDictionary CloneWithout(PdfName key) => (PdfDictionary)PdfContainerCopier.Copy(this, key);

    /// <summary>Creates an empty dictionary that refuses a caller's change: the reader's, which fills it through
    /// <see cref="SetEntry"/>, <see cref="TryAdd"/> and <see cref="RemoveEntry"/>.</summary>
    internal static PdfDictionary CreateReadOnly(int capacity = 0) => new(capacity, readOnly: true);

    /// <summary>
    /// Creates an empty trailer that refuses a caller's change, as <see cref="CreateReadOnly"/> does, with a refusal that names
    /// <see cref="Documents.IPdfDocument.SetInfo"/>: a trailer belongs to no object <see cref="Documents.IPdfDocument.SetObject"/>
    /// could record (#667).
    /// </summary>
    internal static PdfDictionary CreateReadOnlyTrailer(int capacity = 0) => new(capacity, readOnly: true, isTrailer: true);

    /// <summary>Sets an entry whether or not the dictionary is read-only: the reader's own, as it builds what it reads.</summary>
    internal void SetEntry(PdfName key, PdfObject value) => _entries[key] = value;

    /// <summary>Removes an entry whether or not the dictionary is read-only: the reader's own, as it builds what it reads.</summary>
    internal bool RemoveEntry(PdfName key) => _entries.Remove(key);

    /// <summary>
    /// Removes every entry of a writable dictionary, keeping the room it has: the entries set after it are enumerated in the
    /// order they are set, as in a new one. A save's own, which writes many pages through one (<c>PageReattachment</c>, in <c>AdCodicem.Pdf</c>).
    /// </summary>
    internal void Clear()
    {
        ThrowIfReadOnly();
        _entries.Clear();
    }

    /// <summary>
    /// Adds an entry unless the dictionary has one for <paramref name="key"/> already, and says whether it did: one lookup,
    /// where asking first and setting after takes two. It does so whether or not the dictionary is read-only.
    /// </summary>
    internal bool TryAdd(PdfName key, PdfObject value) => _entries.TryAdd(key, value);

    /// <summary>Returns a non-allocating enumerator over the entries.</summary>
    public Dictionary<PdfName, PdfObject>.Enumerator GetEnumerator() => _entries.GetEnumerator();

    IEnumerator<KeyValuePair<PdfName, PdfObject>> IEnumerable<KeyValuePair<PdfName, PdfObject>>.GetEnumerator() =>
        _entries.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => _entries.GetEnumerator();

    /// <summary>Throws the refusal a change to an object read from a document meets.</summary>
    private void ThrowIfReadOnly()
    {
        if (IsReadOnly)
        {
            throw new InvalidOperationException(_isTrailer ? PdfContainerCopier.TrailerReadOnlyMessage : PdfContainerCopier.ReadOnlyMessage("dictionary"));
        }
    }

    /// <summary>
    /// Describes the dictionary for a debugger or a log by its <c>/Type</c> and its count of entries, as in
    /// <c>&lt;&lt;/Type /Page ... 3 entries&gt;&gt;</c>, or by its count alone when its <c>/Type</c> is no name.
    /// </summary>
    /// <remarks>
    /// The type is quoted as <see cref="PdfName.ToString"/> quotes a name: printable ASCII, bounded, whatever the file
    /// wrote. The entries themselves are not described.
    /// </remarks>
    public override string ToString()
    {
        var count = _entries.Count;
        return this[PdfName.Type] is PdfName type
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"<</Type {type} ... {count} {(count == 1 ? "entry" : "entries")}>>")
            : string.Create(CultureInfo.InvariantCulture, $"<<dictionary of {count}>>");
    }
}
