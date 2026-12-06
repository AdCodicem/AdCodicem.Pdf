using System.Buffers;
using System.Security.Cryptography;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// The writer's output: a pooled buffer in front of a stream, which counts every byte it was given and, when asked, hashes
/// them for the file identifier.
/// </summary>
/// <remarks>
/// Bytes go to the stream a full buffer at a time, so that the stream sees a few large writes rather than one per token,
/// and the position of the next byte is known without asking the stream, which may not seek. The hash, a SHA-256, takes the
/// bytes as they leave the buffer, a whole buffer a call; <see cref="GetHash"/> takes the ones still pending too, without
/// writing them. The buffer is rented from <see cref="ArrayPool{T}.Shared"/> and returned on <see cref="Dispose"/>; the
/// stream is the caller's, never closed here.
/// </remarks>
internal sealed class PdfOutputBuffer : IBufferWriter<byte>, IDisposable
{
    /// <summary>How many bytes the buffer holds before they go to the stream: 64 KB.</summary>
    internal const int Capacity = 64 * 1024;

    private readonly Stream _stream;
    private readonly IncrementalHash? _hash;
    private byte[]? _buffer;
    private int _pending;
    private int _hashed;
    private long _flushed;

    /// <summary>Initializes an output over <paramref name="stream"/>.</summary>
    /// <param name="stream">The stream the bytes go to, written forward only.</param>
    /// <param name="hash">Whether to hash the bytes for <see cref="GetHash"/>.</param>
    /// <param name="hashSeed">Bytes the hash takes before any written here: for an update, the previous identifier.</param>
    public PdfOutputBuffer(Stream stream, bool hash, ReadOnlySpan<byte> hashSeed = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (!stream.CanWrite)
        {
            throw new ArgumentException("The stream does not write.", nameof(stream));
        }

        _stream = stream;
        _buffer = ArrayPool<byte>.Shared.Rent(Capacity);

        if (hash)
        {
            _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            _hash.AppendData(hashSeed);
        }
    }

    /// <summary>Gets how many bytes were written, those still in the buffer included: the position of the next byte.</summary>
    public long Position => _flushed + _pending;

    /// <summary>
    /// Gets whether the stream threw as it was given bytes: what it holds is then unknown, and the output gives it nothing
    /// more.
    /// </summary>
    public bool Faulted { get; private set; }

    /// <inheritdoc/>
    public void Advance(int count)
    {
        var buffer = Buffer;
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, buffer.Length - _pending);
        _pending += count;
    }

    /// <inheritdoc/>
    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        var start = Reserve(sizeHint);
        return Buffer.AsMemory(start);
    }

    /// <inheritdoc/>
    public Span<byte> GetSpan(int sizeHint = 0)
    {
        // The buffer is read after the room is made: making it may rent a larger one.
        var start = Reserve(sizeHint);
        return Buffer.AsSpan(start);
    }

    /// <summary>Writes <paramref name="bytes"/>, a buffer at a time.</summary>
    public void Write(ReadOnlySpan<byte> bytes)
    {
        while (!bytes.IsEmpty)
        {
            var room = GetSpan(1);
            var count = Math.Min(room.Length, bytes.Length);
            bytes[..count].CopyTo(room);
            _pending += count;
            bytes = bytes[count..];
        }
    }

    /// <summary>Gives the stream every byte the buffer holds.</summary>
    /// <exception cref="InvalidOperationException">The stream threw at an earlier write.</exception>
    public void Flush()
    {
        var buffer = Buffer;

        if (Faulted)
        {
            throw new InvalidOperationException("The stream threw at an earlier write: what it holds is unfinished.");
        }

        if (_pending == 0)
        {
            return;
        }

        HashPending(buffer);

        try
        {
            _stream.Write(buffer, 0, _pending);
        }
        catch
        {
            Faulted = true;
            throw;
        }

        _flushed += _pending;
        _pending = 0;
        _hashed = 0;
    }

    /// <summary>Returns the first <paramref name="length"/> bytes of the SHA-256 of every byte written so far, the seed first.</summary>
    /// <remarks>The hash goes on: bytes written after it are hashed after these, for nothing reads it twice.</remarks>
    /// <exception cref="InvalidOperationException">The output was built not to hash.</exception>
    public byte[] GetHash(int length)
    {
        if (_hash is null)
        {
            throw new InvalidOperationException("The output was built not to hash what it writes.");
        }

        HashPending(Buffer);
        var hash = _hash.GetCurrentHash();
        return hash.AsSpan(0, Math.Min(length, hash.Length)).ToArray();
    }

    /// <summary>Returns the buffer to the pool and stops hashing; the stream stays open.</summary>
    public void Dispose()
    {
        if (_buffer is { } buffer)
        {
            _buffer = null;
            ArrayPool<byte>.Shared.Return(buffer);
            _hash?.Dispose();
        }
    }

    private byte[] Buffer => _buffer ?? throw new ObjectDisposedException(nameof(PdfOutputBuffer));

    /// <summary>Makes room for at least <paramref name="sizeHint"/> bytes, and returns where it starts.</summary>
    private int Reserve(int sizeHint)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
        var size = Math.Max(sizeHint, 1);
        var buffer = Buffer;

        if (buffer.Length - _pending < size)
        {
            Flush();

            // A piece larger than the buffer, which none of the library's writers asks for, is given a larger buffer.
            // The larger one is rented before the other is returned: a failed rent leaves the output its buffer.
            if (buffer.Length < size)
            {
                var larger = ArrayPool<byte>.Shared.Rent(size);
                ArrayPool<byte>.Shared.Return(buffer);
                _buffer = larger;
            }
        }

        return _pending;
    }

    private void HashPending(byte[] buffer)
    {
        if (_hash is not null && _hashed < _pending)
        {
            _hash.AppendData(buffer, _hashed, _pending - _hashed);
            _hashed = _pending;
        }
    }
}
