using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Gives the objects of one source that the copier may share their structural key (M06, *Deep copy and deduplication*): a
/// SHA-256 of the object's canonical form, each reference replaced by its target's key, so that two font dictionaries pointing
/// at equal font programs through different object numbers have one key.
/// </summary>
/// <remarks>
/// <para>
/// The canonical form is exact: every value with its type — an integer and a real of equal value differ —, a dictionary's
/// entries in the order of their names' bytes, a string's bytes whatever its spelling, and a stream's dictionary without
/// <c>/Length</c> followed by its data as encoded. A color profile — a stream giving an integer <c>/N</c> and no
/// <c>/Type</c> or <c>/Subtype</c>, the form ISO 32000-1, 8.6.5.5, gives an ICC stream — is keyed on its decoded bytes and
/// on its dictionary without its filters, as producers write one profile under several encodings; one that does not decode is
/// keyed as encoded.
/// </para>
/// <para>
/// An object has no key — it is copied as itself, never shared — when the source says it must not be shared
/// (<see cref="PdfObjectCopier.Shareable"/>), when it is missing, when it holds a stream as a direct value, a reference
/// that reads no object of the source — one of the caller's with no source, or into another document —, or a dictionary
/// with a key into a parent tree, which an invalid file may write direct (#939), or when its
/// closure holds one that has no key, a cycle included: a cycle falls back to identity. A color profile is decoded to be keyed
/// through the operation's <see cref="ProfileDecoding"/>, each encoding once and each document's within its bound, and only the
/// digest of its bytes is kept. Keys are worked out with an explicit stack, never recursion, each object once:
/// what is kept is a key, or its absence, per object met.
/// </para>
/// <para>
/// The canonical form reaches the hash through a buffer: a tag, a word or a name's character is one call into the platform's
/// cryptography when given alone, which cost a fifth of a merge (#1067). The bytes hashed, and so the keys, are the same.
/// </para>
/// </remarks>
internal sealed class StructuralKeys(PdfObjectCopier copier) : IDisposable
{
    /// <summary>The key of each object worked out, or null for one that has none.</summary>
    private readonly Dictionary<PdfObjectId, ObjectKey?> _keys = [];

    /// <summary>The objects whose key is being worked out: one met again closes a cycle.</summary>
    private readonly HashSet<PdfObjectId> _open = [];

    /// <summary>The key of each profile an output intent names (<see cref="ProfileKeyOf"/>), worked out once.</summary>
    private readonly Dictionary<PdfObjectId, ObjectKey?> _profileKeys = [];

    private readonly Stack<Frame> _frames = new();
    private readonly Stack<PdfObject> _walk = new();
    private readonly List<PdfObjectId> _references = [];
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    /// <summary>
    /// The canonical form appended and not yet hashed: the first <see cref="_pendingCount"/> bytes. Rented, and given back when
    /// the keys are disposed, as a merge builds a copier, and so these keys, for each part.
    /// </summary>
    private readonly byte[] _pending = ArrayPool<byte>.Shared.Rent(PendingLength);

    private int _pendingCount;

    private bool _disposed;

    /// <summary>
    /// The bytes gathered before they are hashed: past a few dictionaries' worth, a larger buffer saves no call that counts.
    /// Data as long as the buffer goes to the hash by itself, a stream's pieces of
    /// <see cref="DocumentRewriter.CopyBufferLength"/> among them.
    /// </summary>
    private const int PendingLength = 4096;

    /// <summary>The objects keyed, for the tests.</summary>
    internal int Count => _keys.Count;

    /// <summary>Gives the key of object <paramref name="id"/>, or null when it has none.</summary>
    /// <exception cref="Diagnostics.PdfLimitExceededException">A read was cut by a guard, as <see cref="PdfObjectCopier.Read"/> says.</exception>
    public ObjectKey? KeyOf(PdfObjectId id)
    {
        if (_keys.TryGetValue(id, out var known))
        {
            return known;
        }

        _frames.Push(new Frame(id, null));

        while (_frames.Count > 0)
        {
            var frame = _frames.Pop();

            if (_keys.ContainsKey(frame.Id))
            {
                continue;
            }

            if (frame.Value is { } value)
            {
                _ = _open.Remove(frame.Id);
                _keys[frame.Id] = value is PdfStream stream ? HashStream(frame.Id, stream) : Hash(value);
                continue;
            }

            if (_open.Contains(frame.Id))
            {
                // Met again on the way down: the frame that opened it works it out.
                continue;
            }

            var read = copier.ReadPruned(frame.Id);

            if (read is PdfNull || !copier.Shareable(frame.Id, read))
            {
                _keys[frame.Id] = null;
                continue;
            }

            if (!Collect(read))
            {
                _keys[frame.Id] = null;
                continue;
            }

            _ = _open.Add(frame.Id);
            _frames.Push(new Frame(frame.Id, read));

            for (var i = _references.Count - 1; i >= 0; i--)
            {
                var child = _references[i];

                if (!_keys.ContainsKey(child) && !_open.Contains(child))
                {
                    _frames.Push(new Frame(child, null));
                }
            }
        }

        return _keys[id];
    }

    /// <summary>
    /// Gives the key of <paramref name="value"/>, a direct value of the source, as <see cref="KeyOf"/> gives an object's: each
    /// object it refers to keyed first; null when it holds what no key names, or refers to an object that has none.
    /// </summary>
    /// <exception cref="Diagnostics.PdfLimitExceededException">A read was cut by a guard, as <see cref="PdfObjectCopier.Read"/> says.</exception>
    public ObjectKey? KeyOfValue(PdfObject value)
    {
        if (value is PdfReference or PdfStream || !Collect(value))
        {
            return value is PdfReference reference && copier.OfSource(reference) ? KeyOf(reference.Id) : null;
        }

        var references = _references.ToArray();

        foreach (var id in references)
        {
            if (KeyOf(id) is null)
            {
                return null;
            }
        }

        return Hash(value);
    }

    /// <summary>
    /// Lists in <see cref="_references"/> the objects <paramref name="value"/> refers to, in the order it writes them; false
    /// when it holds what no key can name: a stream held as a direct value, whose data a key would have to read apart, a
    /// reference that reads no object of the source, or a dictionary that holds a key into a parent tree, which belongs to
    /// one part's tree as the object that holds it does (#939).
    /// </summary>
    private bool Collect(PdfObject value)
    {
        _references.Clear();
        _walk.Clear();
        _walk.Push(value is PdfStream stream ? stream.Dictionary : value);

        while (_walk.Count > 0)
        {
            switch (_walk.Pop())
            {
                case PdfReference reference:
                    if (!copier.OfSource(reference))
                    {
                        return false;
                    }

                    _references.Add(reference.Id);
                    break;
                case PdfArray array:
                    for (var i = array.Count - 1; i >= 0; i--)
                    {
                        _walk.Push(array[i]);
                    }

                    break;
                case PdfDictionary dictionary when PdfObjectCopier.HoldsStructureKey(dictionary):
                    return false;
                case PdfDictionary dictionary:
                    PushValues(dictionary);
                    break;
                case PdfStream:
                    return false;
            }
        }

        return true;
    }

    private void PushValues(PdfDictionary dictionary)
    {
        var start = _walk.Count;

        foreach (var (_, entry) in dictionary)
        {
            _walk.Push(entry);
        }

        // The entries are popped in the order the dictionary holds them.
        Reverse(start);
    }

    /// <summary>Reverses the items pushed on <see cref="_walk"/> since it held <paramref name="start"/>.</summary>
    private void Reverse(int start)
    {
        var count = _walk.Count - start;

        if (count < 2)
        {
            return;
        }

        var items = ArrayPool<PdfObject>.Shared.Rent(count);

        try
        {
            for (var i = 0; i < count; i++)
            {
                items[i] = _walk.Pop();
            }

            for (var i = 0; i < count; i++)
            {
                _walk.Push(items[i]);
            }
        }
        finally
        {
            ArrayPool<PdfObject>.Shared.Return(items, clearArray: true);
        }
    }

    /// <summary>Gives the key of <paramref name="value"/>, whose references are keyed already, or null when one has no key.</summary>
    private ObjectKey? Hash(PdfObject value)
    {
        if (!Append(value, streamDictionary: false, profile: false))
        {
            Reset();
            return null;
        }

        return Finish();
    }

    /// <summary>
    /// Gives the key of the color profile object <paramref name="id"/> names on its decoded bytes alone, whatever dictionary
    /// carries them — the profile an output intent names (M06, *Catalog structures*), whose <c>/Range</c> or
    /// <c>/Alternate</c> no intent reads —; its structural key where it is no profile that decodes.
    /// </summary>
    /// <exception cref="Diagnostics.PdfLimitExceededException">A read was cut by a guard, as <see cref="PdfObjectCopier.Read"/> says.</exception>
    public ObjectKey? ProfileKeyOf(PdfObjectId id)
    {
        if (_profileKeys.TryGetValue(id, out var known))
        {
            return known;
        }

        ObjectKey? key;

        if (copier.Read(id) is not PdfStream stream || copier.Profiles.DigestOf(stream) is not { } digest)
        {
            key = KeyOf(id);
        }
        else
        {
            Tag((byte)'P');
            Digest(digest);
            key = Finish();
        }

        _profileKeys.Add(id, key);
        return key;
    }

    private ObjectKey? HashStream(PdfObjectId id, PdfStream stream)
    {
        // An attachment the caller added is read once by the copy that writes it, never to be keyed.
        if (stream.Data is AttachmentContent)
        {
            return null;
        }

        var digest = copier.Profiles.DigestOf(stream);
        var profile = digest is not null;
        Tag((byte)(profile ? 'I' : 'S'));

        if (!Append(stream.Dictionary, streamDictionary: true, profile))
        {
            Reset();
            return null;
        }

        if (digest is { } decoded)
        {
            Digest(decoded);
            return Finish();
        }

        var data = stream.Data;
        Length(data.Length);
        var buffer = ArrayPool<byte>.Shared.Rent(DocumentRewriter.CopyBufferLength);

        try
        {
            var whole = ReadOnlyMemory<byte>.Empty;
            var read = 0L;

            while (read < data.Length)
            {
                // An image can be hundreds of megabytes long.
                copier.Check();
                var piece = data.ReadPiece(read, buffer, ref whole);

                if (piece.IsEmpty)
                {
                    break;
                }

                AppendBytes(piece.Span);
                read += piece.Length;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return Finish();
    }

    /// <summary>
    /// Whether a stream whose dictionary is <paramref name="dictionary"/> is a color profile: an integer <c>/N</c>, and no
    /// <c>/Type</c> or <c>/Subtype</c>, which an image, a form, a font program or an object stream gives.
    /// </summary>
    internal static bool IsProfile(PdfDictionary dictionary) =>
        dictionary.GetRaw(PdfName.N) is PdfInteger && !dictionary.ContainsKey(PdfName.Type) && !dictionary.ContainsKey(PdfName.Subtype);

    /// <summary>
    /// Appends the canonical form of <paramref name="value"/> — a stream's dictionary without <c>/Length</c>, and without its
    /// filters for a <paramref name="profile"/> keyed decoded —; false when a reference in it has no key.
    /// </summary>
    private bool Append(PdfObject value, bool streamDictionary, bool profile)
    {
        _walk.Clear();
        _walk.Push(value);
        var top = value;

        while (_walk.Count > 0)
        {
            var item = _walk.Pop();

            switch (item)
            {
                case PdfNull:
                    Tag((byte)'n');
                    break;
                case PdfBoolean boolean:
                    Tag(boolean.Value ? (byte)'t' : (byte)'f');
                    break;
                case PdfInteger integer:
                    Tag((byte)'i');
                    Word(integer.Value);
                    break;
                case PdfReal real:
                    Tag((byte)'r');
                    Word(BitConverter.DoubleToInt64Bits(real.Value));
                    break;
                case PdfString text:
                    Tag((byte)'s');
                    Length(text.Bytes.Length);
                    AppendBytes(text.Bytes.Span);
                    break;
                case PdfName name:
                    Name(name);
                    break;
                case PdfReference reference:
                    if (!_keys.TryGetValue(reference.Id, out var target) || target is not { } found)
                    {
                        return false;
                    }

                    Tag((byte)'R');
                    Digest(found);
                    break;
                case PdfArray array:
                    Tag((byte)'a');
                    Length(array.Count);

                    for (var i = array.Count - 1; i >= 0; i--)
                    {
                        _walk.Push(array[i]);
                    }

                    break;
                case PdfDictionary dictionary:
                    AppendDictionary(dictionary, streamDictionary && ReferenceEquals(dictionary, top), profile);
                    break;
            }
        }

        return true;
    }

    /// <summary>
    /// Appends a dictionary's tag and count, and pushes its entries in the order of their names' bytes; the top dictionary of a
    /// stream leaves its <c>/Length</c> out, and its filters for a profile.
    /// </summary>
    private void AppendDictionary(PdfDictionary dictionary, bool top, bool profile)
    {
        var names = ArrayPool<PdfName>.Shared.Rent(dictionary.Count);
        var count = 0;

        try
        {
            foreach (var (name, _) in dictionary)
            {
                if (top && (name == PdfName.Length || profile && (name == PdfName.Filter || name == PdfName.DecodeParms || name == DL)))
                {
                    continue;
                }

                names[count++] = name;
            }

            Array.Sort(names, 0, count, NameOrder.Instance);
            Tag((byte)'D');
            Length(count);

            // Pushed last first: a name, then its value, in the order of the names.
            for (var i = count - 1; i >= 0; i--)
            {
                _walk.Push(dictionary.GetRaw(names[i])!);
                _walk.Push(names[i]);
            }
        }
        finally
        {
            ArrayPool<PdfName>.Shared.Return(names, clearArray: true);
        }
    }

    private static readonly PdfName DL = PdfName.Get("DL");

    private void Name(PdfName name)
    {
        Tag((byte)'N');
        var value = name.Value;
        Length(value.Length);

        foreach (var unit in value)
        {
            BinaryPrimitives.WriteUInt16BigEndian(Take(sizeof(char)), unit);
        }
    }

    private void Tag(byte tag) => Take(1)[0] = tag;

    private void Length(long length) => Word(length);

    private void Digest(ObjectKey digest) => digest.CopyTo(Take(ObjectKey.Length));

    private void Word(long word) => BinaryPrimitives.WriteInt64BigEndian(Take(sizeof(long)), word);

    /// <summary>Gives the next <paramref name="length"/> bytes of the buffer to write, the buffer hashed first if they do not fit.</summary>
    /// <remarks><paramref name="length"/> is at most <see cref="ObjectKey.Length"/>, far below <see cref="PendingLength"/>.</remarks>
    private Span<byte> Take(int length)
    {
        // Disposed, the buffer is the pool's again, perhaps someone else's already: nothing may be written into it. Every form
        // starts with a tag, so this check comes before any byte of it.
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (length > PendingLength - _pendingCount)
        {
            Flush();
        }

        var taken = _pending.AsSpan(_pendingCount, length);
        _pendingCount += length;
        return taken;
    }

    /// <summary>
    /// Appends <paramref name="bytes"/> to the buffer, hashed first when they do not fit in what is left of it; bytes as long as
    /// the buffer go to the hash directly.
    /// </summary>
    private void AppendBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > PendingLength - _pendingCount)
        {
            Flush();

            if (bytes.Length >= PendingLength)
            {
                _hash.AppendData(bytes);
                return;
            }
        }

        bytes.CopyTo(_pending.AsSpan(_pendingCount));
        _pendingCount += bytes.Length;
    }

    /// <summary>Hashes what the buffer holds, and empties it.</summary>
    private void Flush()
    {
        if (_pendingCount > 0)
        {
            _hash.AppendData(_pending.AsSpan(0, _pendingCount));
            _pendingCount = 0;
        }
    }

    private ObjectKey Finish()
    {
        Flush();
        Span<byte> hash = stackalloc byte[ObjectKey.Length];
        _ = _hash.GetHashAndReset(hash);
        return ObjectKey.From(hash);
    }

    private void Reset()
    {
        _pendingCount = 0;
        Span<byte> discarded = stackalloc byte[ObjectKey.Length];
        _ = _hash.GetHashAndReset(discarded);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        // Given back once: a buffer returned twice would be rented to two users at once.
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _hash.Dispose();
        ArrayPool<byte>.Shared.Return(_pending);
    }

    /// <summary>An object whose key is worked out: its value once read, its references pushed above it.</summary>
    private readonly record struct Frame(PdfObjectId Id, PdfObject? Value);

    /// <summary>Orders names by their value, ordinal: the bytes a name is written with, in order.</summary>
    private sealed class NameOrder : IComparer<PdfName>
    {
        public static readonly NameOrder Instance = new();

        public int Compare(PdfName? x, PdfName? y) => string.CompareOrdinal(x?.Value, y?.Value);
    }
}
