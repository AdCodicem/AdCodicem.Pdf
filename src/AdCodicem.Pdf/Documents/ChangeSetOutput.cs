using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Writes what a copy of pages and the merges of a catalog make into the change set of the document the pages are inserted
/// into (#1038): each number reserved one the document gives a new object, each value written the value the map gives it,
/// each reference made one of the document's. Nothing reaches the change set before <see cref="Commit"/> records it all.
/// </summary>
/// <remarks>
/// <para>
/// A value is rebuilt as <see cref="PdfObjectSerializer"/> would write it: a reference the map gives no number left out of a
/// dictionary and written as a reference to a null object, or null, elsewhere (<see cref="IPdfReferenceMap.MapNothing"/>);
/// a stream held as a direct value written as the object the map gives it; a dictionary inside another written with the
/// entries the map gives in place of its own (<see cref="IPdfReferenceMap.Replacing"/>). It is walked with a stack of its own,
/// never recursion, as deep as the serializer's bound, and every container rebuilt, so that the change set holds nothing of
/// the source's.
/// </para>
/// <para>
/// The values are held until <see cref="Commit"/>, so that the document reads as it was while the merges read it, and an
/// insertion refused leaves it untouched. A stream's data stays where it is: the change set holds the source's data, which
/// the save reads, a piece at a time, from the document it came from. That document must then stay open, and its file
/// unchanged, while the document is used (<see cref="PdfChangeSet.Sources"/>).
/// </para>
/// </remarks>
internal sealed class ChangeSetOutput(PdfDocument document, int maxDepth) : IObjectOutput
{
    /// <summary>The objects written, in the order they were, each with whether its number is one the output reserved.</summary>
    private readonly List<(PdfObjectId Id, PdfObject Value, bool Added)> _written = [];

    /// <summary>The containers rebuilt and not yet closed, innermost last.</summary>
    private Frame[] _frames = new Frame[16];

    /// <summary>The numbers the document's file names, which no new object is given; read at the first number reserved.</summary>
    private NamedNumbers? _named;

    /// <summary>The first number the output could give: every number at or above it is one it gave.</summary>
    private long _first = long.MaxValue;

    /// <summary>The next number to try.</summary>
    private long _next;

    /// <inheritdoc/>
    public int Room => int.MaxValue;

    /// <summary>Gets the document the output writes into.</summary>
    public PdfDocument Document => document;

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">No object number is left.</exception>
    public PdfObjectId Reserve()
    {
        if (_named is not { } named)
        {
            (_next, named) = document.NewNumbers();
            _named = named;
            _first = _next;
        }

        var number = named.Next(_next);

        if (number > int.MaxValue)
        {
            throw new InvalidOperationException(
                "No object number is left above the highest the document names or holds, 2147483647: a new object cannot be numbered.");
        }

        _next = number + 1L;
        return new PdfObjectId((int)number, 0);
    }

    /// <inheritdoc/>
    public void WriteObject(PdfObjectId id, PdfObject value, IPdfReferenceMap? map = null, bool compressed = false)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value is PdfStream)
        {
            throw new ArgumentException("A stream is written with its data, by WriteStream.", nameof(value));
        }

        Hold(id, Rebuild(value, map));
    }

    /// <inheritdoc/>
    public void WriteDictionary(PdfObjectId id, PdfDictionary dictionary, ReadOnlySpan<KeyValuePair<PdfName, PdfObject?>> replaced, IPdfReferenceMap? map, bool compressed = false)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        Hold(id, Rebuild(dictionary, map, replaced));
    }

    /// <inheritdoc/>
    public void WriteStream(PdfObjectId id, PdfDictionary dictionary, ReadOnlySpan<byte> data) =>
        WriteStream(id, dictionary, PdfStreamData.FromMemory(data.ToArray()));

    /// <inheritdoc/>
    /// <remarks>The data is not read: the change set holds it as the source does, read when the document is saved.</remarks>
    public ValueTask WriteStream(
        PdfObjectId id, PdfStream stream, PdfFileReader monitor, byte[] buffer, IPdfReferenceMap map, bool flush, CancellationToken cancellationToken)
    {
        WriteStream(id, stream.Dictionary, stream.Data, map);
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Writes stream <paramref name="id"/> with <paramref name="data"/>, read when the document is saved, under
    /// <paramref name="dictionary"/>'s entries, its references given their numbers by <paramref name="map"/>, and its length
    /// the data's: one the caller's data knows only once read is left for the save to write.
    /// </summary>
    public void WriteStream(PdfObjectId id, PdfDictionary dictionary, PdfStreamData data, IPdfReferenceMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        HoldStream(id, dictionary, data, map);
    }

    /// <summary>
    /// Writes stream <paramref name="id"/> as <see cref="WriteStream(PdfObjectId, PdfDictionary, PdfStreamData, IPdfReferenceMap)"/>
    /// does, the references <paramref name="dictionary"/> holds being the output's already.
    /// </summary>
    public void WriteStream(PdfObjectId id, PdfDictionary dictionary, PdfStreamData data) => HoldStream(id, dictionary, data, null);

    private void HoldStream(PdfObjectId id, PdfDictionary dictionary, PdfStreamData data, IPdfReferenceMap? map)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        ArgumentNullException.ThrowIfNull(data);
        KeyValuePair<PdfName, PdfObject?> length = new(PdfName.Length, data is AttachmentContent ? null : PdfInteger.Create(data.Length));
        Hold(id, new PdfStream((PdfDictionary)Rebuild(dictionary, map, [length]), data));
    }

    /// <inheritdoc/>
    public ValueTask FlushAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <summary>
    /// Records every object written in the document's change set, in the order they were written: those numbered by
    /// <see cref="Reserve"/> as added, the others as changed.
    /// </summary>
    public void Commit()
    {
        foreach (var (id, value, added) in _written)
        {
            document.RecordWritten(id, value, added);
        }

        _written.Clear();
    }

    /// <summary>Holds <paramref name="value"/> for object <paramref name="id"/> until <see cref="Commit"/>.</summary>
    private void Hold(PdfObjectId id, PdfObject value) => _written.Add((id, value, id.Number >= _first));

    /// <summary>
    /// Gives <paramref name="value"/> as the serializer would write it under <paramref name="map"/>, as a value of the document:
    /// every container rebuilt, every reference one of the document's.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="map">What gives each reference its number; null to take each as it is.</param>
    /// <param name="replaced">The entries the outermost dictionary is written with in place of its own: left out where the value is null.</param>
    /// <exception cref="PdfWriteException">
    /// The value nests deeper than the bound, or holds a stream where no map gives it a number.
    /// </exception>
    internal PdfObject Rebuild(PdfObject value, IPdfReferenceMap? map, ReadOnlySpan<KeyValuePair<PdfName, PdfObject?>> replaced = default)
    {
        if (value is not (PdfDictionary or PdfArray))
        {
            return Element(value, map);
        }

        var depth = 0;
        var root = Open(ref depth, value);

        while (depth > 0)
        {
            ref var frame = ref _frames[depth - 1];

            if (frame.Target is PdfDictionary into)
            {
                if (!frame.Entries.MoveNext())
                {
                    // The replaced entries are written as they are given, last: the outermost's the caller's, another's the map's.
                    Replace(into, depth == 1 ? replaced : frame.Replaced);
                    frame = default;
                    depth--;
                    continue;
                }

                var (key, entry) = frame.Entries.Current;

                if (depth == 1 ? IsReplaced(replaced, key) : IsReplaced(frame.Replaced, key))
                {
                    continue;
                }

                switch (entry)
                {
                    case PdfReference reference:
                        // A dictionary's entry whose reference names nothing is no entry (ISO 32000-1, 7.3.7).
                        if (map is null)
                        {
                            into.Set(key, document.ReferenceTo(reference.Id));
                        }
                        else if (map.TryMap(reference, out var mapped))
                        {
                            into.Set(key, document.ReferenceTo(mapped));
                        }

                        break;
                    case PdfDictionary nested:
                        into.Set(key, Open(ref depth, nested, map?.Replacing(nested)));
                        break;
                    case PdfArray array:
                        into.Set(key, Open(ref depth, array));
                        break;
                    default:
                        into.Set(key, Element(entry, map));
                        break;
                }
            }
            else
            {
                var target = (PdfArray)frame.Target;
                var source = frame.Array!;

                if (frame.Index >= source.Count)
                {
                    frame = default;
                    depth--;
                    continue;
                }

                var element = source[frame.Index++];
                target.Add(element switch
                {
                    PdfDictionary nested => Open(ref depth, nested, map?.Replacing(nested)),
                    PdfArray array => Open(ref depth, array),
                    _ => Element(element, map),
                });
            }
        }

        return root;
    }

    /// <summary>Opens the rebuild of <paramref name="container"/>, one level deeper, and gives the container rebuilt.</summary>
    /// <exception cref="PdfWriteException">The container would be one level past the bound.</exception>
    private PdfObject Open(ref int depth, PdfObject container, KeyValuePair<PdfName, PdfObject?>[]? replaced = null)
    {
        if (depth >= maxDepth)
        {
            throw new PdfWriteException(string.Create(
                CultureInfo.InvariantCulture,
                $"The object nests containers deeper than {maxDepth}, the bound a reader follows (PdfReaderLimits.MaxNestingDepth): it would read as null."));
        }

        if (depth == _frames.Length)
        {
            Array.Resize(ref _frames, (int)Math.Min(2L * _frames.Length, maxDepth));
        }

        PdfObject target;

        if (container is PdfDictionary dictionary)
        {
            target = new PdfDictionary(dictionary.Count) { IsCut = dictionary.IsCut };
            _frames[depth++] = new Frame(target, dictionary.GetEnumerator(), replaced: replaced);
        }
        else
        {
            var array = (PdfArray)container;
            target = new PdfArray(array.Count) { IsCut = array.IsCut };
            _frames[depth++] = new Frame(target, array: array);
        }

        return target;
    }

    /// <summary>
    /// Gives a value that is no dictionary nor array as the serializer writes it: a reference given its number, or one to a
    /// null object, or null; a stream held direct as the object the map gives it; anything else as it is.
    /// </summary>
    private PdfObject Element(PdfObject value, IPdfReferenceMap? map)
    {
        switch (value)
        {
            case PdfReference reference when map is null:
                return document.ReferenceTo(reference.Id);
            case PdfReference reference:
                if (map.TryMap(reference, out var mapped))
                {
                    return document.ReferenceTo(mapped);
                }

                var nothing = map.MapNothing(reference.Id);
                return nothing == default ? PdfNull.Instance : document.ReferenceTo(nothing);
            case PdfStream stream when map is not null:
                return document.ReferenceTo(map.MapStream(stream));
            case PdfStream:
                throw new PdfWriteException(
                    "A stream stands where a direct value does: a stream is written only as an indirect object, its dictionary and its data by the writer.");
            default:
                return value;
        }
    }

    /// <summary>Adds the entries <paramref name="replaced"/> gives with a value to <paramref name="into"/>, each reference one of the document's.</summary>
    private void Replace(PdfDictionary into, ReadOnlySpan<KeyValuePair<PdfName, PdfObject?>> replaced)
    {
        foreach (var (key, value) in replaced)
        {
            switch (value)
            {
                case null:
                    break;
                case PdfReference reference:
                    into.Set(key, document.ReferenceTo(reference.Id));
                    break;
                case PdfArray array:
                    var scalars = new PdfArray(array.Count);

                    for (var i = 0; i < array.Count; i++)
                    {
                        scalars.Add(array[i] is PdfReference held ? document.ReferenceTo(held.Id) : array[i]);
                    }

                    into.Set(key, scalars);
                    break;
                default:
                    into.Set(key, value);
                    break;
            }
        }
    }

    private static bool IsReplaced(ReadOnlySpan<KeyValuePair<PdfName, PdfObject?>> replaced, PdfName key)
    {
        foreach (var (name, _) in replaced)
        {
            if (name == key)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// A container being rebuilt: the container made, and where its source's entries or elements stand, with the entries a
    /// dictionary inside another is written with in place of its own.
    /// </summary>
    private struct Frame(
        PdfObject target,
        Dictionary<PdfName, PdfObject>.Enumerator entries = default,
        PdfArray? array = null,
        KeyValuePair<PdfName, PdfObject?>[]? replaced = null)
    {
        public readonly PdfObject Target = target;
        public Dictionary<PdfName, PdfObject>.Enumerator Entries = entries;
        public readonly PdfArray? Array = array;
        public readonly KeyValuePair<PdfName, PdfObject?>[]? Replaced = replaced;
        public int Index;
    }
}
