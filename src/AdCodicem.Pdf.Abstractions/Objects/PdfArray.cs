using System.Collections;
using System.Globalization;

namespace AdCodicem.Pdf.Objects;

/// <summary>Represents a PDF array.</summary>
/// <remarks>
/// An array read from a document is read-only (<see cref="IsReadOnly"/>, ADR 59): the reader's cache may let it go and read
/// it again, so an edit made in place would vanish. To change one, take a writable copy with <see cref="Clone"/> and record
/// the object holding it with <see cref="Documents.IPdfDocument.SetObject"/>. An array built with a constructor is writable.
/// </remarks>
public sealed class PdfArray : PdfObject, IReadOnlyList<PdfObject>
{
    /// <summary>How many entries <see cref="CloneToExtend"/> leaves room for: those one annotation adds, or a few.</summary>
    private const int Room = 4;

    private readonly List<PdfObject> _items;

    /// <summary>Initializes an empty array.</summary>
    public PdfArray() => _items = [];

    /// <summary>Initializes an empty array with room for <paramref name="capacity"/> entries.</summary>
    public PdfArray(int capacity) => _items = new List<PdfObject>(capacity);

    /// <summary>Initializes an array containing <paramref name="items"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
    /// <exception cref="ArgumentException">An item is null, which <see cref="Add"/> refuses too (#615).</exception>
    public PdfArray(IEnumerable<PdfObject> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        _items = [.. items];

        for (var index = 0; index < _items.Count; index++)
        {
            if (_items[index] is null)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The item at index {index} is null; an array holds no C# null, but PdfNull.Instance."),
                    nameof(items));
            }
        }
    }

    /// <summary>Initializes an empty array that refuses a caller's change.</summary>
    private PdfArray(bool readOnly)
    {
        _items = [];
        IsReadOnly = readOnly;
    }

    /// <summary>
    /// Gets a value indicating whether the array refuses a change: true for one read from a document; false for one a caller
    /// built, or took from <see cref="Clone"/>.
    /// </summary>
    public bool IsReadOnly { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the file, the object, or what a limit lets be read of it, ends before the
    /// <c>]</c> that closes the array, as the parser that reads it says: it may lack entries.
    /// </summary>
    internal bool IsCut { get; set; }

    /// <summary>Gets the entry at <paramref name="index"/>, without resolving indirect references.</summary>
    public PdfObject this[int index] => _items[index];

    /// <inheritdoc/>
    public int Count => _items.Count;

    /// <summary>Gets the entry at <paramref name="index"/>, following indirect references.</summary>
    public PdfObject Resolved(int index) => _items[index].Resolve();

    /// <summary>Appends an entry.</summary>
    /// <exception cref="InvalidOperationException">The array is read-only (<see cref="IsReadOnly"/>).</exception>
    public void Add(PdfObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ThrowIfReadOnly();
        _items.Add(item);
    }

    /// <summary>Inserts an entry at <paramref name="index"/>.</summary>
    /// <exception cref="InvalidOperationException">The array is read-only (<see cref="IsReadOnly"/>).</exception>
    public void Insert(int index, PdfObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ThrowIfReadOnly();
        _items.Insert(index, item);
    }

    /// <summary>Replaces the entry at <paramref name="index"/>.</summary>
    /// <exception cref="InvalidOperationException">The array is read-only (<see cref="IsReadOnly"/>).</exception>
    public void Set(int index, PdfObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ThrowIfReadOnly();
        _items[index] = item;
    }

    /// <summary>Removes the entry at <paramref name="index"/>.</summary>
    /// <exception cref="InvalidOperationException">The array is read-only (<see cref="IsReadOnly"/>).</exception>
    public void RemoveAt(int index)
    {
        ThrowIfReadOnly();
        _items.RemoveAt(index);
    }

    /// <summary>Removes every entry.</summary>
    /// <exception cref="InvalidOperationException">The array is read-only (<see cref="IsReadOnly"/>).</exception>
    public void Clear()
    {
        ThrowIfReadOnly();
        _items.Clear();
    }

    /// <summary>
    /// Returns a writable copy of the array's direct content: every entry, in order, a dictionary or an array it holds
    /// directly copied in its turn, as deep as they nest, and every other value — a reference, a stream, a scalar — the same
    /// instance.
    /// </summary>
    /// <remarks>
    /// A reference stays a reference to the same object. A container held twice is copied once, and held twice by the copy;
    /// one that holds itself — only a caller can build one — gives a copy that holds itself.
    /// </remarks>
    public PdfArray Clone() => (PdfArray)PdfContainerCopier.Copy(this);

    /// <summary>
    /// Returns a writable copy to add entries to, with room for some: what <see cref="Clone"/> gives, but that the containers a
    /// writable array holds directly, which are ours or a caller's, are the same instances. It costs a copy of the references, so
    /// that an array added to again and again is not gone through, entry by entry, each time (#1465).
    /// </summary>
    internal PdfArray CloneToExtend()
    {
        if (IsReadOnly)
        {
            return Clone();
        }

        var copy = new PdfArray(_items.Count + Room) { IsCut = IsCut };
        copy._items.AddRange(_items);
        return copy;
    }

    /// <summary>Creates an empty array that refuses a caller's change: the reader's, which fills it through
    /// <see cref="AddEntry"/>.</summary>
    internal static PdfArray CreateReadOnly() => new(readOnly: true);

    /// <summary>Appends an entry whether or not the array is read-only: the reader's own, as it builds what it reads.</summary>
    internal void AddEntry(PdfObject item) => _items.Add(item);

    /// <summary>Returns a non-allocating enumerator over the entries.</summary>
    public List<PdfObject>.Enumerator GetEnumerator() => _items.GetEnumerator();

    IEnumerator<PdfObject> IEnumerable<PdfObject>.GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();

    /// <summary>Throws the refusal a change to an object read from a document meets.</summary>
    private void ThrowIfReadOnly()
    {
        if (IsReadOnly)
        {
            throw new InvalidOperationException(PdfContainerCopier.ReadOnlyMessage("array"));
        }
    }

    /// <inheritdoc/>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"[array of {_items.Count}]");
}
