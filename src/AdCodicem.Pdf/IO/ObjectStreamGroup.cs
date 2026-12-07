using System.Buffers;
using System.Globalization;
using System.IO.Compression;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// The objects <see cref="PdfWriter"/> gathers into the object stream it writes next (ISO 32000-1, 7.5.7): their bytes, one
/// after the other, and the number and offset of each, which the stream's header lists.
/// </summary>
/// <remarks>
/// <para>
/// A group holds at most <see cref="MaxObjects"/> objects and <see cref="MaxDecodedLength"/> bytes of decoded data — the
/// header and the objects —: constants, so that the same objects in the same order make the same streams (invariant 6), and
/// a reader decodes one small stream to reach any of them (M03, *Cross-reference output*).
/// </para>
/// <para>
/// The objects' bytes are held in one pooled buffer the writer keeps for the save, reused from group to group: it grows to
/// the largest object serialized into it, an object larger than a group being written on its own.
/// </para>
/// </remarks>
internal sealed class ObjectStreamGroup : IBufferWriter<byte>, IDisposable
{
    /// <summary>The most objects a stream holds: 100.</summary>
    internal const int MaxObjects = 100;

    /// <summary>The most bytes a stream's data holds decoded, its header included: 64 KB.</summary>
    internal const int MaxDecodedLength = 64 * 1024;

    /// <summary>The longest header a group writes: for each object, ten digits of number, five of offset and two spaces.</summary>
    private const int MaxHeaderLength = MaxObjects * 17;

    private byte[]? _buffer = ArrayPool<byte>.Shared.Rent(MaxDecodedLength);
    private readonly int[] _numbers = new int[MaxObjects];
    private readonly int[] _offsets = new int[MaxObjects];
    private int _headerLength;

    /// <summary>Gets how many objects the group holds.</summary>
    public int Count { get; private set; }

    /// <summary>Gets where the next object's bytes start: the length of what the group's objects hold.</summary>
    public int Length { get; private set; }

    /// <summary>Gets how many bytes the buffer holds before it grows.</summary>
    public int Capacity => Buffer.Length;

    /// <summary>Gets the number of the object at <paramref name="index"/>.</summary>
    public int NumberAt(int index) => _numbers[index];

    /// <summary>Gets the bytes from <paramref name="start"/> to the end: what was serialized since <see cref="Length"/> was <paramref name="start"/>.</summary>
    public ReadOnlySpan<byte> From(int start) => Buffer.AsSpan(start, Length - start);

    /// <summary>
    /// Whether the object <paramref name="number"/>, serialized from <paramref name="start"/> to the end, fits among the
    /// objects the group holds before it: their number and the decoded length both within their bounds.
    /// </summary>
    public bool Fits(int number, int start) =>
        Count < MaxObjects && _headerLength + EntryLength(number, start) + Length <= MaxDecodedLength;

    /// <summary>
    /// Whether the object <paramref name="number"/>, serialized from <paramref name="start"/> to the end, fits a group of
    /// its own: when it does not, it is written on its own, and the group goes on without it.
    /// </summary>
    public bool FitsAlone(int number, int start) => EntryLength(number, 0) + Length - start <= MaxDecodedLength;

    /// <summary>Drops what was serialized from <paramref name="start"/> to the end, and keeps the group's objects.</summary>
    public void Truncate(int start) => Length = start;

    /// <summary>
    /// Returns to the pool a buffer an object larger than a group grew, for one of a group's size holding what the group
    /// holds: what the save keeps rented past that object's turn is a group, not its largest object.
    /// </summary>
    public void Shrink()
    {
        var buffer = Buffer;

        if (buffer.Length <= 2 * MaxDecodedLength)
        {
            return;
        }

        var smaller = ArrayPool<byte>.Shared.Rent(Math.Max(Length, MaxDecodedLength));
        buffer.AsSpan(0, Length).CopyTo(smaller);
        ArrayPool<byte>.Shared.Return(buffer);
        _buffer = smaller;
    }

    /// <summary>Takes the object <paramref name="number"/>, serialized from <paramref name="start"/> to the end, into the group.</summary>
    public void Add(int number, int start)
    {
        _numbers[Count] = number;
        _offsets[Count] = start;
        _headerLength += EntryLength(number, start);
        Count++;
    }

    /// <summary>
    /// Empties the group of its objects, and keeps what was serialized from <paramref name="keep"/> to the end, moved to the
    /// start — an object that did not fit, which starts the next group or is written on its own —; nothing when
    /// <paramref name="keep"/> is <see cref="Length"/>.
    /// </summary>
    public void Clear(int keep)
    {
        var buffer = Buffer;
        var length = Length - keep;

        // The kept bytes move to the start of the buffer: the copy handles the overlap.
        buffer.AsSpan(keep, length).CopyTo(buffer);
        Length = length;
        Count = 0;
        _headerLength = 0;
    }

    /// <summary>
    /// Compresses the group's data — its header, then the objects' bytes up to <paramref name="end"/> — with Flate into
    /// <paramref name="compressed"/>, emptied first, and returns the header's length, the stream's <c>/First</c>.
    /// </summary>
    public int Compress(MemoryStream compressed, int end)
    {
        Span<byte> header = stackalloc byte[MaxHeaderLength];
        var length = 0;

        for (var i = 0; i < Count; i++)
        {
            // A number and an offset, each followed by a space (ISO 32000-1, 7.5.7): both fit their digits by construction.
            _ = _numbers[i].TryFormat(header[length..], out var written, default, CultureInfo.InvariantCulture);
            length += written;
            header[length++] = (byte)' ';
            _ = _offsets[i].TryFormat(header[length..], out written, default, CultureInfo.InvariantCulture);
            length += written;
            header[length++] = (byte)' ';
        }

        compressed.SetLength(0);

        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(header[..length]);
            zlib.Write(Buffer.AsSpan(0, end));
        }

        return length;
    }

    /// <inheritdoc/>
    public void Advance(int count)
    {
        var buffer = Buffer;
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, buffer.Length - Length);
        Length += count;
    }

    /// <inheritdoc/>
    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        // The buffer is read after the room is made: making it may rent a larger one.
        var start = Reserve(sizeHint);
        return Buffer.AsMemory(start);
    }

    /// <inheritdoc/>
    public Span<byte> GetSpan(int sizeHint = 0)
    {
        var start = Reserve(sizeHint);
        return Buffer.AsSpan(start);
    }

    /// <summary>Returns the buffer to the pool.</summary>
    public void Dispose()
    {
        if (_buffer is { } buffer)
        {
            _buffer = null;
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private byte[] Buffer => _buffer ?? throw new ObjectDisposedException(nameof(ObjectStreamGroup));

    /// <summary>Makes room for at least <paramref name="sizeHint"/> bytes after <see cref="Length"/>, and returns where it starts.</summary>
    private int Reserve(int sizeHint)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
        var buffer = Buffer;
        var size = Math.Max(sizeHint, 1);

        if (buffer.Length - Length < size)
        {
            // An object no array holds, which no file's object reaches under the reader's limits, is refused rather than
            // given less room than asked.
            if ((long)Length + size > Array.MaxLength)
            {
                throw new Diagnostics.PdfWriteException("An object serializes to more bytes than an array holds: no object stream, and no object of its own, can be built from it.");
            }

            // The buffer doubles, as far as an array goes: an object larger than a group, written on its own all the same,
            // is held whole until it is, as the reader holds it whole once parsed.
            var wanted = Math.Max((long)Length + size, 2L * buffer.Length);
            var larger = ArrayPool<byte>.Shared.Rent((int)Math.Min(wanted, Array.MaxLength));
            buffer.AsSpan(0, Length).CopyTo(larger);
            ArrayPool<byte>.Shared.Return(buffer);
            _buffer = larger;
        }

        return Length;
    }

    /// <summary>The bytes an object's entry takes in the header: its number, its offset, and a space after each.</summary>
    private static int EntryLength(int number, int offset) => Digits(number) + Digits(offset) + 2;

    private static int Digits(int value)
    {
        var digits = 1;

        while (value >= 10)
        {
            value /= 10;
            digits++;
        }

        return digits;
    }
}
