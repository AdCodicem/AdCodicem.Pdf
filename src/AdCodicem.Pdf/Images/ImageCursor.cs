using System.Buffers;
using System.Buffers.Binary;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// Reads an image file forward, from any position, through one buffer: what the container parsers read headers with. No read
/// goes past the file's end, and each refill checks the caller's token, so that a walk over a long file can be canceled.
/// </summary>
internal sealed class ImageCursor(PdfFileSource source, CancellationToken cancellationToken) : IDisposable
{
    private const int BufferLength = 16 * 1024;

    /// <summary>What a look ahead reads: twice the longest segment, so that many of them cost two reads of the file, not one each.</summary>
    private const int AheadLength = 128 * 1024;

    private byte[] _buffer = ArrayPool<byte>.Shared.Rent(BufferLength);
    private long _start;
    private int _count;

    /// <summary>Gets the file's length.</summary>
    public long Length { get; } = source.Length;

    /// <summary>Gets or sets the offset the next read starts at; one past the file's end reads nothing.</summary>
    public long Position { get; set; }

    /// <summary>Gets how many bytes are left from <see cref="Position"/>.</summary>
    public long Left => Math.Max(0, Length - Position);

    /// <summary>Reads one byte; -1 at the end of the file.</summary>
    public int ReadByte()
    {
        var held = Held();

        if (held.IsEmpty)
        {
            return -1;
        }

        Position++;
        return held[0];
    }

    /// <summary>Fills <paramref name="bytes"/>; false, the position unspecified, where the file ends before.</summary>
    public bool TryRead(Span<byte> bytes)
    {
        while (!bytes.IsEmpty)
        {
            var held = Held();

            if (held.IsEmpty)
            {
                return false;
            }

            var count = Math.Min(held.Length, bytes.Length);
            held[..count].CopyTo(bytes);
            bytes = bytes[count..];
            Position += count;
        }

        return true;
    }

    /// <summary>Reads two bytes, the most significant first.</summary>
    public bool TryReadUInt16(out int value)
    {
        Span<byte> bytes = stackalloc byte[2];
        var read = TryRead(bytes);
        value = read ? BinaryPrimitives.ReadUInt16BigEndian(bytes) : 0;
        return read;
    }

    /// <summary>Reads four bytes, the most significant first.</summary>
    public bool TryReadUInt32(out uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        var read = TryRead(bytes);
        value = read ? BinaryPrimitives.ReadUInt32BigEndian(bytes) : 0;
        return read;
    }

    /// <summary>Goes past the next <paramref name="value"/>; false, at the end of the file, where there is none.</summary>
    public bool SkipPast(byte value)
    {
        while (true)
        {
            var held = Held();

            if (held.IsEmpty)
            {
                return false;
            }

            var at = held.IndexOf(value);

            if (at >= 0)
            {
                Position += at + 1;
                return true;
            }

            Position += held.Length;
        }
    }

    /// <summary>
    /// Whether a marker of a JPEG file starts at <paramref name="offset"/>, at most a segment past <see cref="Position"/>, which
    /// stays where it is: a byte 255, then one that is not 0.
    /// </summary>
    public bool IsMarker(long offset)
    {
        if (offset > Length - 2)
        {
            return false;
        }

        if (Position < _start || offset + 2 > _start + _count)
        {
            if (_buffer.Length < AheadLength)
            {
                var small = _buffer;
                _buffer = ArrayPool<byte>.Shared.Rent(AheadLength);
                ArrayPool<byte>.Shared.Return(small);
            }

            Fill(AheadLength);
        }

        var at = (int)(offset - _start);
        return at + 2 <= _count && _buffer[at] == 0xFF && _buffer[at + 1] != 0;
    }

    /// <inheritdoc/>
    public void Dispose() => ArrayPool<byte>.Shared.Return(_buffer);

    /// <summary>Gives the bytes held from the position on, reading more where none is: empty at the end of the file.</summary>
    private ReadOnlySpan<byte> Held()
    {
        if (Position < _start || Position >= _start + _count)
        {
            Fill(BufferLength);
        }

        return _buffer.AsSpan((int)(Position - _start), (int)(_start + _count - Position));
    }

    /// <summary>Reads up to <paramref name="length"/> bytes from the position on in the place of those held.</summary>
    private void Fill(int length)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _start = Position;
        var count = (int)Math.Min(length, Left);

        // The source is asked only for bytes within its length (#167).
        _count = count == 0 ? 0 : source.Fill(Position, _buffer.AsSpan(0, count));
    }
}
