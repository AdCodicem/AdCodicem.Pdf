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
/// closure holds one that has no key, a cycle included: a cycle falls back to identity. A color profile of at most
/// <see cref="MaxProfileLength"/> bytes encoded is decoded whole to be keyed, under the reader's
/// <c>MaxDecodedStreamLength</c>: the one stream the keys hold, as profiles are small. Keys are worked out with an explicit stack, never recursion, each object once:
/// what is kept is a key, or its absence, per object met.
/// </para>
/// </remarks>
internal sealed class StructuralKeys(PdfObjectCopier copier) : IDisposable
{
    /// <summary>The key of each object worked out, or null for one that has none.</summary>
    private readonly Dictionary<PdfObjectId, ObjectKey?> _keys = [];

    /// <summary>The objects whose key is being worked out: one met again closes a cycle.</summary>
    private readonly HashSet<PdfObjectId> _open = [];

    private readonly Stack<Frame> _frames = new();
    private readonly Stack<PdfObject> _walk = new();
    private readonly List<PdfObjectId> _references = [];
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    /// <summary>
    /// The longest encoded data of a color profile keyed on its decoded bytes: 1 MB. An internal bound, as the key's choice
    /// changes no output a valid file gives beyond sharing: ICC profiles run from a few kilobytes to about 1 MB, and one past
    /// it is keyed as encoded, still shared with an equal encoding.
    /// </summary>
    internal const int MaxProfileLength = 1024 * 1024;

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
                _keys[frame.Id] = Hash(value);
                continue;
            }

            if (_open.Contains(frame.Id))
            {
                // Met again on the way down: the frame that opened it works it out.
                continue;
            }

            var read = copier.Read(frame.Id);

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
        if (value is PdfStream stream)
        {
            return HashStream(stream);
        }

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
        if (copier.Read(id) is not PdfStream stream || !TryDecodeProfile(stream, out var decoded))
        {
            return KeyOf(id);
        }

        Tag((byte)'P');
        Length(decoded.Length);
        _hash.AppendData(decoded.Span);
        return Finish();
    }

    private ObjectKey? HashStream(PdfStream stream)
    {
        // An attachment the caller added is read once by the copy that writes it, never to be keyed.
        if (stream.Data is AttachmentContent)
        {
            return null;
        }

        var profile = TryDecodeProfile(stream, out var decoded);
        Tag((byte)(profile ? 'I' : 'S'));

        if (!Append(stream.Dictionary, streamDictionary: true, profile))
        {
            Reset();
            return null;
        }

        if (profile)
        {
            Length(decoded.Length);
            _hash.AppendData(decoded.Span);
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
                var piece = data.ReadPiece(read, buffer, ref whole);

                if (piece.IsEmpty)
                {
                    break;
                }

                _hash.AppendData(piece.Span);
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
    /// Decodes <paramref name="stream"/> where it is a color profile of at most <see cref="MaxProfileLength"/> bytes encoded
    /// whose filters decode it whole; false otherwise, the profile then keyed as encoded.
    /// </summary>
    private static bool TryDecodeProfile(PdfStream stream, out ReadOnlyMemory<byte> decoded)
    {
        decoded = ReadOnlyMemory<byte>.Empty;

        // A profile larger than MaxProfileLength encoded is keyed as encoded: the copy never decodes, and keying one must not
        // cost what a small bomb shaped like a profile would.
        if (!IsProfile(stream.Dictionary) || stream.Data.Length > MaxProfileLength)
        {
            return false;
        }

        try
        {
            // Decoded aside: what decoding meets is the copy's affair, not the source's diagnostics.
            decoded = PdfFilterPipeline.Decode(stream, new PdfDiagnostics(), endHidden: false, reachedBefore: false, out var leftEncoded, out var cut, out var undecoded);
            return !leftEncoded && !cut && !undecoded;
        }
        catch (PdfLimitExceededException)
        {
            // A document opened to throw at a guard: the profile is keyed as encoded, which the copy needs no guard for.
            return false;
        }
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
        Span<byte> key = stackalloc byte[ObjectKey.Length];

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
                    _hash.AppendData(text.Bytes.Span);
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
                    found.CopyTo(key);
                    _hash.AppendData(key);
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
        Span<byte> units = stackalloc byte[2];

        foreach (var unit in value)
        {
            BinaryPrimitives.WriteUInt16BigEndian(units, unit);
            _hash.AppendData(units);
        }
    }

    private void Tag(byte tag)
    {
        Span<byte> one = stackalloc byte[1];
        one[0] = tag;
        _hash.AppendData(one);
    }

    private void Length(long length) => Word(length);

    private void Word(long word)
    {
        Span<byte> bytes = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(bytes, word);
        _hash.AppendData(bytes);
    }

    private ObjectKey Finish()
    {
        Span<byte> hash = stackalloc byte[ObjectKey.Length];
        _ = _hash.GetHashAndReset(hash);
        return ObjectKey.From(hash);
    }

    private void Reset()
    {
        Span<byte> discarded = stackalloc byte[ObjectKey.Length];
        _ = _hash.GetHashAndReset(discarded);
    }

    /// <inheritdoc/>
    public void Dispose() => _hash.Dispose();

    /// <summary>An object whose key is worked out: its value once read, its references pushed above it.</summary>
    private readonly record struct Frame(PdfObjectId Id, PdfObject? Value);

    /// <summary>Orders names by their value, ordinal: the bytes a name is written with, in order.</summary>
    private sealed class NameOrder : IComparer<PdfName>
    {
        public static readonly NameOrder Instance = new();

        public int Compare(PdfName? x, PdfName? y) => string.CompareOrdinal(x?.Value, y?.Value);
    }
}
