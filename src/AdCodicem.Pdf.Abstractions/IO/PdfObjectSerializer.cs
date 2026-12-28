using System.Buffers;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// Writes one object as PDF syntax into an <see cref="IBufferWriter{T}"/>, as the reader's parser reads it back: the same
/// object, value for value, but for a dictionary's entries whose value is null, which it reads as none (ISO 32000-1, 7.3.7).
/// </summary>
/// <remarks>
/// <para>
/// Integers as they are; a real as the shortest decimal that reads back to its value, with no exponent and always with a
/// decimal point (<see cref="PdfReal.Format"/>); a name's bytes, each outside <c>!</c> to <c>~</c>, the number sign and the
/// delimiters written <c>#xx</c>; a string in the notation it was read in, a literal one with its parentheses, its
/// backslashes and its carriage returns escaped — a raw carriage return reads back as a line feed (ISO 32000-2, 7.3.4.2);
/// a dictionary in its enumeration order, an entry whose value is null written <c>/Key null</c>, and an array in order. One
/// space separates the tokens of a container, none follows its opening or precedes its closing:
/// <c>&lt;&lt;/Type /Page /Kids [3 0 R]&gt;&gt;</c>.
/// </para>
/// <para>
/// Nesting is followed with a stack of its own, never by recursion, and bounded by <see cref="MaxDepth"/>, the bound the
/// parser follows, <see cref="Documents.PdfReaderLimits.MaxNestingDepth"/>: a container past it is refused. Under a bound
/// raised far past the default, the parser's thread stack may cut sooner what was written, as it cuts what a file nests. A
/// stream is written by the writer, its dictionary through this, its data after. The output is never asked for more than
/// <see cref="MinimumRoom"/> bytes at a time. Writing an object allocates nothing once the stack, and from
/// <see cref="CheckedFromDepth"/> the set of containers open, have grown to the deepest object written, whose capacity
/// they keep.
/// </para>
/// <para>
/// What cannot be written throws <see cref="PdfWriteException"/>, which of what the reader reads only a stream an invalid
/// file writes inside a container reaches (#613): what was written before is left unfinished in the output, for the
/// caller to discard. One serializer writes one object at a time.
/// </para>
/// </remarks>
internal sealed class PdfObjectSerializer
{
    /// <summary>
    /// The least room the serializer asks the output for at a time: enough for any token but a name's or a string's, which
    /// are written in pieces, so that an output with a buffer of its own is never asked to hold one whole.
    /// </summary>
    private const int MinimumRoom = 512;

    /// <summary>
    /// The depth from which the containers open are kept in a set, so that one holding itself is refused under any bound: it
    /// nests without end, and comes back to the set within as many containers as its loop holds. Below it, the objects
    /// written pay nothing for the check, and a loop under the default bound meets the bound first.
    /// </summary>
    private const int CheckedFromDepth = Documents.PdfReaderLimits.DefaultNestingDepth;

    /// <summary>A literal string's bytes that are written escaped: a parenthesis, a backslash and a carriage return.</summary>
    private static readonly SearchValues<byte> LiteralEscaped = SearchValues.Create("()\\\r"u8);

    private Frame[] _frames = new Frame[8];

    /// <summary>The containers open from <see cref="CheckedFromDepth"/> on; created when an object first nests that deep.</summary>
    private HashSet<PdfObject>? _deepOpen;

    /// <summary>The array <see cref="_continuation"/> follows the elements of, wherever it is written; null for none.</summary>
    private PdfArray? _continued;

    /// <summary>The references written after <see cref="_continued"/>'s elements (<see cref="Continue"/>).</summary>
    private ReadOnlyMemory<PdfObjectId> _continuation;

    /// <summary>Initializes a serializer that writes containers nested up to <paramref name="maxDepth"/> deep.</summary>
    /// <param name="maxDepth">
    /// How deeply containers may nest, the parser's bound: the document's <see cref="Documents.PdfReaderLimits.MaxNestingDepth"/>.
    /// </param>
    public PdfObjectSerializer(int maxDepth = Documents.PdfReaderLimits.DefaultNestingDepth)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDepth);
        MaxDepth = maxDepth;
    }

    /// <summary>Gets how deeply containers may nest: a container inside <see cref="MaxDepth"/> others is refused.</summary>
    public int MaxDepth { get; }

    /// <summary>
    /// Has every write of <paramref name="array"/> — that instance, wherever it stands — followed its elements with a reference
    /// to each of <paramref name="references"/>, in order, given its identifier by the map as a reference the array held
    /// would be: what a repair attaches at a page tree root's end, written without an array that holds them (#849).
    /// </summary>
    /// <param name="array">The array continued, known by its identity.</param>
    /// <param name="references">The objects referred to, as the document written names them.</param>
    public void Continue(PdfArray array, ReadOnlyMemory<PdfObjectId> references)
    {
        ArgumentNullException.ThrowIfNull(array);
        _continued = array;
        _continuation = references;
    }

    /// <summary>
    /// Writes <paramref name="value"/> into <paramref name="output"/>, each reference it holds given its identifier by
    /// <paramref name="map"/> when there is one — a reference to nothing written <c>null</c>, a stream held as a direct
    /// value written as the reference <paramref name="map"/> gives it, and a dictionary inside another with the entries it
    /// gives in place of its own (<see cref="IPdfReferenceMap.Replacing"/>) —, or as it is.
    /// </summary>
    /// <exception cref="PdfWriteException">The object holds a value no output holds, as that type lists them.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="output"/> gave less room than it was asked for.</exception>
    public void Write(PdfObject value, IBufferWriter<byte> output, IPdfReferenceMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(output);
        Write(value, output, [], map);
    }

    /// <summary>
    /// Writes <paramref name="dictionary"/> into <paramref name="output"/> with some of its entries replaced: each key of
    /// <paramref name="replaced"/> is left out where the dictionary has it, and written last, in the order given, with its
    /// value, or not at all when the value is null.
    /// </summary>
    /// <remarks>
    /// What the writer writes in a dictionary it did not build: a stream's <c>/Length</c>, which only the writer knows, and a
    /// trailer's <c>/Size</c>, <c>/ID</c> and the entries of the previous file it drops. A replacing value is a scalar, or an
    /// array of scalars — the identifier —, written inside the dictionary and held to the same bound as its own values. The
    /// dictionary's own references are given their identifiers by <paramref name="map"/> when there is one, as
    /// <see cref="Write(PdfObject, IBufferWriter{byte}, IPdfReferenceMap)"/> gives them; the replacing values are written as they are.
    /// </remarks>
    /// <exception cref="ArgumentException">A replacing value is a dictionary, a stream, or an array holding a container.</exception>
    /// <exception cref="PdfWriteException">The dictionary holds a value no output holds, as that type lists them.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="output"/> gave less room than it was asked for.</exception>
    public void WriteDictionary(PdfDictionary dictionary, IBufferWriter<byte> output, ReadOnlySpan<KeyValuePair<PdfName, PdfObject?>> replaced, IPdfReferenceMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        ArgumentNullException.ThrowIfNull(output);

        foreach (var (key, value) in replaced)
        {
            ArgumentNullException.ThrowIfNull(key, nameof(replaced));

            if (value is PdfDictionary or PdfStream || (value is PdfArray array && !HoldsScalars(array)))
            {
                throw new ArgumentException($"The value replacing {key} is a container; a replacing value is a scalar or an array of scalars.", nameof(replaced));
            }
        }

        Write(dictionary, output, replaced, map);
    }

    private void Write(PdfObject value, IBufferWriter<byte> output, ReadOnlySpan<KeyValuePair<PdfName, PdfObject?>> replaced, IPdfReferenceMap? map)
    {
        var sink = new Sink(output);
        var depth = 0;

        try
        {
            while (true)
            {
                switch (value)
                {
                    case PdfDictionary dictionary:
                        {
                            // A dictionary inside another is written with the entries the map gives in place of its own.
                            var nested = depth > 0 ? map?.Replacing(dictionary) : null;
                            Open(ref depth, dictionary) = new Frame(dictionary, nested);
                            sink.Write("<<"u8);
                            break;
                        }

                    case PdfArray array:
                        Open(ref depth, array) = new Frame(array);
                        sink.WriteByte((byte)'[');
                        break;
                    default:
                        WriteScalar(ref sink, value, map);
                        break;
                }

                // The next value: the next entry or element of the innermost container, closing those that are done.
                while (true)
                {
                    if (depth == 0)
                    {
                        sink.Commit();
                        return;
                    }

                    ref var frame = ref _frames[depth - 1];

                    if (frame.Next(out var key, out var next))
                    {
                        // A dictionary's replaced entries are written when it closes: the outermost's the caller's, another's the map's.
                        if (key is not null && (depth == 1 ? !replaced.IsEmpty && IsReplaced(replaced, key) : frame.Replaced is { } own && IsReplaced(own, key)))
                        {
                            continue;
                        }

                        // A dictionary's entry whose reference the map cannot give names nothing, and is no entry (ISO
                        // 32000-1, 7.3.7): it is left out, as the reader leaves out one whose value is null, so that the
                        // output reads back as it is written. The reference is mapped once, here.
                        var mapped = default(PdfObjectId);
                        var entry = key is not null && map is not null ? next as PdfReference : null;

                        if (entry is not null && !map!.TryMap(entry, out mapped))
                        {
                            continue;
                        }

                        if (frame.Written++ > 0)
                        {
                            sink.WriteByte((byte)' ');
                        }

                        if (key is not null)
                        {
                            WriteName(ref sink, key);
                            sink.WriteByte((byte)' ');
                        }

                        if (entry is not null)
                        {
                            WriteReference(ref sink, mapped);
                            continue;
                        }

                        value = next;
                        break;
                    }

                    if (frame.Elements is null)
                    {
                        if (depth == 1)
                        {
                            WriteReplacements(ref sink, ref frame, replaced, depth);
                        }
                        else if (frame.Replaced is { } own)
                        {
                            WriteReplacements(ref sink, ref frame, own, depth);
                        }

                        sink.Write(">>"u8);
                    }
                    else
                    {
                        if (_continued is not null && ReferenceEquals(frame.Container, _continued))
                        {
                            WriteContinuation(ref sink, ref frame, map);
                        }

                        sink.WriteByte((byte)']');
                    }

                    Close(ref depth);
                }
            }
        }
        finally
        {
            // A refusal leaves containers open: their references are dropped, so that the serializer holds none.
            while (depth > 0)
            {
                Close(ref depth);
            }
        }
    }

    /// <summary>Opens <paramref name="container"/> inside <paramref name="depth"/> others, and returns its frame.</summary>
    private ref Frame Open(ref int depth, PdfObject container)
    {
        if (depth >= MaxDepth)
        {
            throw new PdfWriteException(string.Create(
                CultureInfo.InvariantCulture,
                $"The object nests containers deeper than {MaxDepth}, the bound a reader follows (PdfReaderLimits.MaxNestingDepth): {Kind(container)} inside {depth} others would read as null."));
        }

        if (depth == _frames.Length)
        {
            Array.Resize(ref _frames, (int)Math.Min(2L * _frames.Length, MaxDepth));
        }

        if (depth >= CheckedFromDepth && !(_deepOpen ??= new HashSet<PdfObject>(ReferenceEqualityComparer.Instance)).Add(container))
        {
            throw new PdfWriteException(string.Create(
                CultureInfo.InvariantCulture,
                $"The object holds {Kind(container)} that holds itself, through the containers inside it: it nests without end."));
        }

        return ref _frames[depth++];
    }

    /// <summary>Closes the innermost of the <paramref name="depth"/> containers open.</summary>
    private void Close(ref int depth)
    {
        ref var frame = ref _frames[--depth];

        if (depth >= CheckedFromDepth)
        {
            _ = _deepOpen!.Remove(frame.Container);
        }

        frame = default;
    }

    private static string Kind(PdfObject container) => container is PdfArray ? "an array" : "a dictionary";

    private static bool IsReplaced(ReadOnlySpan<KeyValuePair<PdfName, PdfObject?>> replaced, PdfName key)
    {
        foreach (var (replacedKey, _) in replaced)
        {
            if (replacedKey.Equals(key))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HoldsScalars(PdfArray array)
    {
        foreach (var element in array)
        {
            if (element is PdfDictionary or PdfArray or PdfStream)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes <paramref name="replaced"/>'s entries in the dictionary <paramref name="frame"/> writes, inside <paramref name="depth"/> containers with it.</summary>
    private void WriteReplacements(ref Sink sink, ref Frame frame, ReadOnlySpan<KeyValuePair<PdfName, PdfObject?>> replaced, int depth)
    {
        foreach (var (key, value) in replaced)
        {
            if (value is null)
            {
                continue;
            }

            if (frame.Written++ > 0)
            {
                sink.WriteByte((byte)' ');
            }

            WriteName(ref sink, key);
            sink.WriteByte((byte)' ');

            if (value is PdfArray array)
            {
                // An array inside the dictionary: a container inside as many as are open.
                if (depth >= MaxDepth)
                {
                    throw new PdfWriteException(string.Create(
                        CultureInfo.InvariantCulture,
                        $"The object nests containers deeper than {MaxDepth}, the bound a reader follows (PdfReaderLimits.MaxNestingDepth): an array inside {depth} others would read as null."));
                }

                sink.WriteByte((byte)'[');

                for (var i = 0; i < array.Count; i++)
                {
                    if (i > 0)
                    {
                        sink.WriteByte((byte)' ');
                    }

                    WriteScalar(ref sink, array[i]);
                }

                sink.WriteByte((byte)']');
            }
            else
            {
                WriteScalar(ref sink, value);
            }
        }
    }

    /// <summary>Writes the references <see cref="Continue"/> gave after the elements of the array <paramref name="frame"/> writes.</summary>
    private void WriteContinuation(ref Sink sink, ref Frame frame, IPdfReferenceMap? map)
    {
        foreach (var id in _continuation.Span)
        {
            if (frame.Written++ > 0)
            {
                sink.WriteByte((byte)' ');
            }

            // As an array's reference element is written: its identifier, or one whose value is null, or null.
            if (map is null)
            {
                WriteReference(ref sink, id);
            }
            else if (map.TryMap(id, out var mapped))
            {
                WriteReference(ref sink, mapped);
            }
            else if (map.MapNothing(id) is var nothing && nothing != default)
            {
                WriteReference(ref sink, nothing);
            }
            else
            {
                sink.Write("null"u8);
            }
        }
    }

    /// <summary>
    /// Writes a value that holds no other: a reference as <paramref name="map"/> gives it, or by the number it holds without
    /// one, which the entries the writer puts in a dictionary already name as the output does.
    /// </summary>
    /// <remarks>One switch for both, an integer first: a method apart for the values without a map made this slower.</remarks>
    private static void WriteScalar(ref Sink sink, PdfObject value, IPdfReferenceMap? map = null)
    {
        switch (value)
        {
            case PdfInteger integer:
                {
                    var room = sink.Room(20);
                    _ = integer.Value.TryFormat(room, out var written, default, CultureInfo.InvariantCulture);
                    sink.Advance(written);
                    break;
                }

            case PdfReal real:
                if (!double.IsFinite(real.Value))
                {
                    throw new PdfWriteException(string.Create(
                        CultureInfo.InvariantCulture,
                        $"A real is {real.Value:R}, which PDF has no notation for: a real is finite."));
                }

                sink.Advance(PdfReal.Format(real.Value, sink.Room(PdfReal.MaxFormattedLength)));
                break;

            case PdfName name:
                WriteName(ref sink, name);
                break;

            case PdfString text:
                WriteString(ref sink, text);
                break;

            case PdfReference reference:
                if (map is null)
                {
                    WriteReference(ref sink, reference.Id);
                }
                else if (map.TryMap(reference, out var mapped))
                {
                    WriteReference(ref sink, mapped);
                }
                else if (map.MapNothing(reference.Id) is var nothing && nothing != default)
                {
                    WriteReference(ref sink, nothing);
                }
                else
                {
                    sink.Write("null"u8);
                }

                break;

            case PdfStream stream when map is not null:
                WriteReference(ref sink, map.MapStream(stream));
                break;

            case PdfBoolean boolean:
                sink.Write(boolean.Value ? "true"u8 : "false"u8);
                break;

            case PdfNull:
                sink.Write("null"u8);
                break;

            default:
                // A stream, the one type left, is an indirect object: its value is never another's entry or element.
                throw new PdfWriteException(
                    "A stream stands where a direct value does: a stream is written only as an indirect object, its dictionary and its data by the writer.");
        }
    }

    private static void WriteName(ref Sink sink, PdfName name)
    {
        if (!name.IsBytes)
        {
            var at = name.Value.AsSpan().IndexOfAnyExceptInRange('\0', '\u00FF');
            throw new PdfWriteException(string.Create(
                CultureInfo.InvariantCulture,
                $"The name {name} holds U+{(int)name.Value[at]:X4} at character {at}, past U+00FF, which no byte carries: PdfName.FromText builds a name from text."));
        }

        sink.WriteByte((byte)'/');

        foreach (var character in name.Value)
        {
            var room = sink.Room(3);
            var value = (byte)character;

            if (PdfCharacters.IsNameVerbatim(value))
            {
                room[0] = value;
                sink.Advance(1);
            }
            else
            {
                room[0] = (byte)'#';
                room[1] = HexDigit(value >> 4);
                room[2] = HexDigit(value & 0xF);
                sink.Advance(3);
            }
        }
    }

    private static void WriteString(ref Sink sink, PdfString text)
    {
        var bytes = text.Bytes.Span;

        if (text.IsHexadecimal)
        {
            sink.WriteByte((byte)'<');

            while (!bytes.IsEmpty)
            {
                var room = sink.Room(2);
                var count = Math.Min(bytes.Length, room.Length / 2);

                for (var i = 0; i < count; i++)
                {
                    room[2 * i] = HexDigit(bytes[i] >> 4);
                    room[(2 * i) + 1] = HexDigit(bytes[i] & 0xF);
                }

                sink.Advance(2 * count);
                bytes = bytes[count..];
            }

            sink.WriteByte((byte)'>');
            return;
        }

        sink.WriteByte((byte)'(');

        while (!bytes.IsEmpty)
        {
            var run = bytes.IndexOfAny(LiteralEscaped);

            if (run < 0)
            {
                sink.Write(bytes);
                break;
            }

            sink.Write(bytes[..run]);
            var room = sink.Room(2);
            room[0] = (byte)'\\';
            room[1] = bytes[run] == (byte)'\r' ? (byte)'r' : bytes[run];
            sink.Advance(2);
            bytes = bytes[(run + 1)..];
        }

        sink.WriteByte((byte)')');
    }

    private static void WriteReference(ref Sink sink, PdfObjectId id)
    {
        // The parser reads a reference whose number is 0 or more and whose generation is 0 to 65,535, object 0 as null.
        if (id.Number < 0 || id.Generation is < 0 or > PdfObjectId.MaxGeneration)
        {
            throw new PdfWriteException(string.Create(
                CultureInfo.InvariantCulture,
                $"A reference names object {id.Number} of generation {id.Generation}, which no file numbers: a number is 0 or more, a generation 0 to 65,535."));
        }

        var room = sink.Room(24);
        _ = id.Number.TryFormat(room, out var written, default, CultureInfo.InvariantCulture);
        room[written++] = (byte)' ';
        _ = id.Generation.TryFormat(room[written..], out var generation, default, CultureInfo.InvariantCulture);
        written += generation;
        " R"u8.CopyTo(room[written..]);
        sink.Advance(written + 2);
    }

    private static byte HexDigit(int value) => (byte)(value < 10 ? '0' + value : 'A' + value - 10);

    /// <summary>A container open: a dictionary and where its enumeration stands, or an array and its next element.</summary>
    private struct Frame
    {
        private Dictionary<PdfName, PdfObject>.Enumerator _entries;
        private int _index;

        public Frame(PdfDictionary dictionary, KeyValuePair<PdfName, PdfObject?>[]? replaced)
        {
            Container = dictionary;
            Replaced = replaced;
            _entries = dictionary.GetEnumerator();
        }

        public Frame(PdfArray array)
        {
            Container = array;
            Elements = array;
        }

        /// <summary>Gets the container.</summary>
        public PdfObject Container { get; }

        /// <summary>Gets the container when it is an array; null for a dictionary.</summary>
        public PdfArray? Elements { get; }

        /// <summary>Gets the entries a dictionary inside another is written with in place of its own (<see cref="IPdfReferenceMap.Replacing"/>); null for none.</summary>
        public KeyValuePair<PdfName, PdfObject?>[]? Replaced { get; }

        /// <summary>Gets or sets how many entries or elements were written.</summary>
        public int Written { get; set; }

        /// <summary>Moves to the next entry or element: its key, null in an array, and its value.</summary>
        public bool Next(out PdfName? key, out PdfObject value)
        {
            if (Elements is { } array)
            {
                key = null;

                if (_index < array.Count)
                {
                    value = array[_index++];
                    return true;
                }

                value = PdfNull.Instance;
                return false;
            }

            if (_entries.MoveNext())
            {
                (key, value) = _entries.Current;
                return true;
            }

            key = null;
            value = PdfNull.Instance;
            return false;
        }
    }

    /// <summary>
    /// The output, asked for room a piece at a time and told what was written once a piece is full: an interface call for
    /// each piece, not for each token.
    /// </summary>
    private ref struct Sink(IBufferWriter<byte> output)
    {
        private Span<byte> _room;
        private int _written;

        /// <summary>
        /// Returns room for at least <paramref name="size"/> bytes, <paramref name="size"/> being <see cref="MinimumRoom"/>
        /// at most: what is left of the piece, or a new piece.
        /// </summary>
        public Span<byte> Room(int size)
        {
            if (_room.Length - _written < size)
            {
                Commit();
                _room = output.GetSpan(MinimumRoom);

                // An output that gives less than it is asked breaks IBufferWriter's contract: what follows would be cut short
                // or loop on a room that never grows.
                if (_room.Length < MinimumRoom)
                {
                    throw new InvalidOperationException(string.Create(
                        CultureInfo.InvariantCulture,
                        $"{output.GetType().Name}.GetSpan returned {_room.Length} bytes when asked for {MinimumRoom}; an IBufferWriter returns at least the size asked."));
                }
            }

            return _room[_written..];
        }

        /// <summary>Says that <paramref name="count"/> bytes of the room were written.</summary>
        public void Advance(int count) => _written += count;

        /// <summary>Writes one byte: a delimiter or a separator.</summary>
        public void WriteByte(byte value)
        {
            if (_written == _room.Length)
            {
                _ = Room(1);
            }

            _room[_written++] = value;
        }

        /// <summary>Writes <paramref name="bytes"/>, in as many pieces as the room asks.</summary>
        public void Write(ReadOnlySpan<byte> bytes)
        {
            while (!bytes.IsEmpty)
            {
                var room = Room(Math.Min(bytes.Length, MinimumRoom));
                var count = Math.Min(bytes.Length, room.Length);
                bytes[..count].CopyTo(room);
                Advance(count);
                bytes = bytes[count..];
            }
        }

        /// <summary>Tells the output what was written, and gives up the room left.</summary>
        public void Commit()
        {
            if (_written > 0)
            {
                output.Advance(_written);
            }

            _room = default;
            _written = 0;
        }
    }
}
