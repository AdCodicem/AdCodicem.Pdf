using System.Buffers;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// The writer's output: a pooled buffer in front of a stream, which counts every byte it was given and, when asked, hashes
/// them for the file identifier.
/// </summary>
/// <remarks>
/// Bytes go to the stream a full buffer at a time, so that the stream sees a few large writes rather than one per token,
/// and the position of the next byte is known without asking the stream, which may not seek. A deferred output never writes
/// to the stream of its own: it grows to hold what it is given, and gives it to the stream only through
/// <see cref="FlushAsync"/>, its <c>WriteAsync</c>, which its writer calls between objects — so that an asynchronous save never
/// calls a stream's synchronous <c>Write</c>, which an ASP.NET Core response body refuses (ADR 61). A held output grows as a
/// deferred one does and gives the stream nothing until its writer is done — an incremental update's revision, built whole
/// so that a region of it can be patched until then (<see cref="Patch"/>) —, then everything at once, through
/// <see cref="Flush"/> or <see cref="FlushAsync"/>. Given a directory, a held output holds no more than its limit in memory
/// (#932): past it, what the buffer holds goes to a temporary file there, its spool, and the buffer starts again; the spool
/// is given to the stream first, read a buffer at a time, and closed on <see cref="Dispose"/>. The buffer doubles as it
/// grows, so that the memory a limit leaves is the first power of two at or past it, 64 KB at least. The hash, a SHA-256, takes the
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
    private readonly string? _spillDirectory;
    private readonly long _spillPast;
    private byte[]? _buffer;
    private int _pending;
    private int _hashed;
    private long _flushed;

    /// <summary>The temporary file a held output gives what it holds past its limit; null until it does.</summary>
    private FileStream? _spoolFile;

    /// <summary>The spool's handle, which every read and write of it goes through, at the offset it names.</summary>
    private SafeFileHandle? _spool;

    /// <summary>How many bytes the spool holds, which come before those the buffer holds.</summary>
    private long _spooled;

    /// <summary>Initializes an output over <paramref name="stream"/>.</summary>
    /// <param name="stream">The stream the bytes go to, written forward only.</param>
    /// <param name="hash">Whether to hash the bytes for <see cref="GetHash"/>.</param>
    /// <param name="hashSeed">Bytes the hash takes before any written here: for an update, the previous identifier.</param>
    /// <param name="deferred">Whether the bytes go to the stream only through <see cref="FlushAsync"/>.</param>
    /// <param name="held">
    /// Whether the output grows to hold every byte it is given, and gives the stream none until <see cref="Flush"/> or
    /// <see cref="FlushAsync"/> is called.
    /// </param>
    /// <param name="spillDirectory">
    /// Where a held output makes its spool, once it would hold more than <paramref name="spillPast"/> bytes in memory; null, the
    /// default, for none: it then holds every byte in memory.
    /// </param>
    /// <param name="spillPast">How many bytes a held output with a spill directory holds in memory at most, but for one piece larger.</param>
    public PdfOutputBuffer(
        Stream stream, bool hash, ReadOnlySpan<byte> hashSeed = default, bool deferred = false, bool held = false, string? spillDirectory = null, long spillPast = long.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (!stream.CanWrite)
        {
            throw new ArgumentException("The stream does not write.", nameof(stream));
        }

        _stream = stream;
        _buffer = ArrayPool<byte>.Shared.Rent(Capacity);
        Deferred = deferred;
        Held = held;
        _spillDirectory = held ? spillDirectory : null;
        _spillPast = SpillLimit(spillPast);

        if (hash)
        {
            _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            _hash.AppendData(hashSeed);
        }
    }

    /// <summary>Gets how many bytes were written, those still in the spool and the buffer included: the position of the next byte.</summary>
    public long Position => _flushed + _spooled + _pending;

    /// <summary>
    /// Gets whether the stream threw as it was given bytes: what it holds is then unknown, and the output gives it nothing
    /// more.
    /// </summary>
    public bool Faulted { get; private set; }

    /// <summary>Gets whether the bytes go to the stream only through <see cref="FlushAsync"/>.</summary>
    public bool Deferred { get; }

    /// <summary>Gets whether the output holds every byte it is given until it is flushed.</summary>
    public bool Held { get; }

    /// <summary>Gets how many bytes the buffer holds that the stream was not given yet.</summary>
    public int Pending => _pending;

    /// <summary>Gets how many more bytes the buffer holds before it is full.</summary>
    public int Room => Buffer.Length - _pending;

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

    /// <summary>
    /// Overwrites the bytes written at <paramref name="position"/> with <paramref name="bytes"/>: bytes the spool or the buffer
    /// still holds, not given to the stream yet.
    /// </summary>
    /// <remarks>
    /// A hash already taken of them — by <see cref="GetHash"/>, or as they went to the spool — is not taken again: the identifier
    /// of an update covers what its revision held when its trailer was written, a placeholder before its patch.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The bytes do not lie wholly between the first byte the stream was not given and the last written.
    /// </exception>
    public void Patch(long position, ReadOnlySpan<byte> bytes)
    {
        var buffer = Buffer;

        if (position < _flushed || position > Position - bytes.Length)
        {
            throw new ArgumentOutOfRangeException(
                nameof(position),
                position,
                "The bytes to patch do not lie wholly among those written and not yet given to the stream.");
        }

        var at = position - _flushed;

        if (at < _spooled)
        {
            var spooled = (int)Math.Min(bytes.Length, _spooled - at);
            RandomAccess.Write(_spool!, bytes[..spooled], at);
            bytes = bytes[spooled..];
            at = _spooled;
        }

        bytes.CopyTo(buffer.AsSpan((int)(at - _spooled), bytes.Length));
    }

    /// <summary>
    /// Gets how many bytes a held output holds, none given to the stream yet: a revision built whole, which the write guard
    /// reads through <see cref="ReadHeld"/> before it is committed.
    /// </summary>
    public long HeldLength
    {
        get
        {
            // The writer lends a finished revision only before it commits it: a held output gives the stream nothing before.
            System.Diagnostics.Debug.Assert(Held && _flushed == 0, "Only a held output, not yet given to the stream, lends its bytes.");
            return _spooled + _pending;
        }
    }

    /// <summary>
    /// Copies into <paramref name="destination"/> the bytes a held output holds from <paramref name="offset"/> on, from its spool
    /// and its buffer, and returns how many: fewer than asked only past <see cref="HeldLength"/>.
    /// </summary>
    public int ReadHeld(long offset, Span<byte> destination)
    {
        var buffer = Buffer;
        System.Diagnostics.Debug.Assert(Held && _flushed == 0, "Only a held output, not yet given to the stream, lends its bytes.");
        var read = 0;

        while (read < destination.Length && offset + read < _spooled)
        {
            var count = RandomAccess.Read(_spool!, destination.Slice(read, (int)Math.Min(destination.Length - read, _spooled - offset - read)), offset + read);

            // The spool is the output's own file, written whole before it is read: it ends short only when taken from under it.
            if (count <= 0)
            {
                return read;
            }

            read += count;
        }

        var at = offset + read - _spooled;

        if (read < destination.Length && at < _pending)
        {
            var count = (int)Math.Min(destination.Length - read, _pending - at);
            buffer.AsSpan((int)at, count).CopyTo(destination[read..]);
            read += count;
        }

        return read;
    }

    /// <summary>Gives the stream every byte the buffer holds, through its synchronous <c>Write</c>.</summary>
    /// <exception cref="InvalidOperationException">The stream threw at an earlier write, or the output is deferred.</exception>
    public void Flush()
    {
        var buffer = Buffer;
        ThrowIfFaulted();

        if (Deferred)
        {
            throw new InvalidOperationException("A deferred output gives its bytes to the stream through FlushAsync alone.");
        }

        if (_spool is not null)
        {
            var copy = ArrayPool<byte>.Shared.Rent(Capacity);

            try
            {
                for (long given = 0; given < _spooled;)
                {
                    var count = Unspool(given, copy);

                    try
                    {
                        _stream.Write(copy, 0, count);
                    }
                    catch
                    {
                        Faulted = true;
                        throw;
                    }

                    given += count;
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(copy);
            }

            Unspooled();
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

    /// <summary>Gives the stream every byte the buffer holds, through its <c>WriteAsync</c> alone.</summary>
    /// <param name="cancellationToken">Given to the stream's write.</param>
    /// <exception cref="InvalidOperationException">The stream threw at an earlier write.</exception>
    public async ValueTask FlushAsync(CancellationToken cancellationToken)
    {
        var buffer = Buffer;
        ThrowIfFaulted();

        if (_spool is not null)
        {
            var copy = ArrayPool<byte>.Shared.Rent(Capacity);

            try
            {
                for (long given = 0; given < _spooled;)
                {
                    var count = Unspool(given, copy);

                    try
                    {
                        await _stream.WriteAsync(copy.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                    }
                    catch
                    {
                        Faulted = true;
                        throw;
                    }

                    given += count;
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(copy);
            }

            Unspooled();
        }

        if (_pending == 0)
        {
            return;
        }

        HashPending(buffer);

        try
        {
            await _stream.WriteAsync(buffer.AsMemory(0, _pending), cancellationToken).ConfigureAwait(false);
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

    /// <summary>Returns the buffer to the pool, deletes the spool and stops hashing; the stream stays open.</summary>
    public void Dispose()
    {
        if (_buffer is { } buffer)
        {
            _buffer = null;
            ArrayPool<byte>.Shared.Return(buffer);
            _hash?.Dispose();
            _spoolFile?.Dispose();
            _spoolFile = null;
            _spool = null;
        }
    }

    private byte[] Buffer => _buffer ?? throw new ObjectDisposedException(nameof(PdfOutputBuffer));

    private void ThrowIfFaulted()
    {
        if (Faulted)
        {
            throw new InvalidOperationException("The stream threw at an earlier write: what it holds is unfinished.");
        }
    }

    /// <summary>
    /// Refuses to hold <paramref name="needed"/> bytes past what one array holds, <see cref="Array.MaxLength"/>: what an
    /// incremental update's revision reaches only when the caller gives it about 2 GB of stream data, held whole until it is
    /// committed, as the object-stream group refuses an object no array holds.
    /// </summary>
    /// <exception cref="Diagnostics.PdfWriteException"><paramref name="needed"/> is past <see cref="Array.MaxLength"/>.</exception>
    internal static void ThrowIfPastArray(long needed)
    {
        if (needed > Array.MaxLength)
        {
            throw new Diagnostics.PdfWriteException(string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"The output must hold {needed} bytes before it gives them to the stream, more than an array holds ({Array.MaxLength}): an incremental update builds its revision whole, so that a refusal writes nothing. Save the document in full, which writes forward, or in several updates, or give the update a temporary file (PdfSaveOptions.TemporaryDirectory, under PdfSaveOptions.IncrementalMemoryLimit)."));
        }
    }

    /// <summary>
    /// Gives how many bytes a held output with a spill directory holds in memory for a limit of <paramref name="spillPast"/>:
    /// no more than an array holds, which the buffer could not grow past, so that a larger limit spills there rather than
    /// refusing the revision (<see cref="ThrowIfPastArray"/>).
    /// </summary>
    internal static long SpillLimit(long spillPast) => Math.Min(spillPast, Array.MaxLength);

    /// <summary>Makes room for at least <paramref name="sizeHint"/> bytes, and returns where it starts.</summary>
    private int Reserve(int sizeHint)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
        var size = Math.Max(sizeHint, 1);
        var buffer = Buffer;

        if (buffer.Length - _pending < size)
        {
            if (Deferred || Held)
            {
                // What the stream is not given yet is kept: a larger buffer takes it, at least twice the size, so that an
                // object of many pieces grows it a few times only. Its length is bounded by what an object, or the table,
                // holds, the writer giving the stream a buffer's worth between them — or, held, by the revision it builds,
                // unless its limit sends what it holds to the spool, the buffer then grown only for a piece it cannot take.
                ThrowIfFaulted();
                var needed = (long)_pending + size;

                if (_spillDirectory is not null && needed > _spillPast)
                {
                    Spill(buffer);

                    if (buffer.Length >= size)
                    {
                        return 0;
                    }

                    needed = size;
                }

                ThrowIfPastArray(needed);
                var larger = ArrayPool<byte>.Shared.Rent((int)Math.Min(Math.Max(needed, 2L * buffer.Length), Array.MaxLength));
                buffer.AsSpan(0, _pending).CopyTo(larger);
                ArrayPool<byte>.Shared.Return(buffer);
                _buffer = larger;
                return _pending;
            }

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

    /// <summary>
    /// Gives the spool what the buffer holds, hashed first, made in the spill directory under a name of its own the first time
    /// (<see cref="Spool"/>).
    /// </summary>
    /// <exception cref="IOException">The file cannot be made or written: the save fails, the stream given nothing.</exception>
    /// <exception cref="UnauthorizedAccessException">The directory refuses the file.</exception>
    private void Spill(byte[] buffer)
    {
        HashPending(buffer);
        _spool ??= Spool();
        RandomAccess.Write(_spool, buffer.AsSpan(0, _pending), _spooled);
        _spooled += _pending;
        _pending = 0;
        _hashed = 0;
    }

    /// <summary>
    /// Makes the spool, which holds the caller's bytes: on Windows, shared with no one and deleted by the system once its
    /// handle closes; elsewhere, where a share mode binds no other process and deletion on close is the runtime's — which a
    /// crash skips, and which would unlink whatever file holds the name by then —, made readable by its owner alone and
    /// unlinked at once, the handle holding its bytes until it closes.
    /// </summary>
    private SafeFileHandle Spool()
    {
        var path = Path.Combine(_spillDirectory!, $".{Guid.NewGuid():N}.tmp");
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None,
            Options = OperatingSystem.IsWindows() ? FileOptions.DeleteOnClose : FileOptions.None,
            BufferSize = 0,
        };

        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        _spoolFile = new FileStream(path, options);
        var handle = _spoolFile.SafeFileHandle;

        if (!OperatingSystem.IsWindows())
        {
            try
            {
                File.Delete(path);
            }
            catch
            {
                // A directory that let the file be made and refuses its removal: the save fails, the spool closed.
                _spoolFile.Dispose();
                _spoolFile = null;
                throw;
            }
        }

        return handle;
    }

    /// <summary>Reads into <paramref name="copy"/> the spool's bytes from <paramref name="offset"/> on, as many as it holds, and returns how many.</summary>
    /// <exception cref="IOException">The spool ends before what it was given: taken from under the output.</exception>
    private int Unspool(long offset, byte[] copy)
    {
        var count = RandomAccess.Read(_spool!, copy.AsSpan(0, (int)Math.Min(copy.Length, _spooled - offset)), offset);
        return count > 0 ? count : throw new IOException("The temporary file the revision was held in ended before what it was given.");
    }

    /// <summary>Counts the spool's bytes as given to the stream, and deletes it.</summary>
    private void Unspooled()
    {
        _flushed += _spooled;
        _spooled = 0;
        _spoolFile!.Dispose();
        _spoolFile = null;
        _spool = null;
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
