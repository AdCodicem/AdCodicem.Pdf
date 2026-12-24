using System.Buffers;
using System.Globalization;
using Microsoft.Win32.SafeHandles;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// The bytes of a PDF file, addressable at random without being held in memory.
/// </summary>
/// <remarks>
/// Everything the reader does goes through windows onto this source. A document is therefore never
/// "loaded": the reader keeps an index of where objects live and reads the few hundred bytes of an object
/// when something asks for it.
/// </remarks>
public abstract class PdfFileSource : IDisposable
{
    /// <summary>Gets the length of the file in bytes.</summary>
    public abstract long Length { get; }

    /// <summary>
    /// Reads into <paramref name="buffer"/> from <paramref name="offset"/>, returning the count read, from 0 to the length
    /// of <paramref name="buffer"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The reader asks a source only for bytes within its length: <paramref name="offset"/> is at least 0, <paramref name="buffer"/>
    /// is never empty, and the two together end at <see cref="Length"/> at most. A source need not accept any other read,
    /// and may refuse one: none comes from the reader, however damaged the file it reads (#167).
    /// </para>
    /// <para>
    /// A read may give fewer bytes than asked, as a source over a store of blocks or a network may: the reader asks again
    /// for the rest, from where the read stopped, until it has them all (#52). A read that gives none ends the data
    /// there: the reader takes nothing of the source past there, while it still takes <see cref="Length"/> for the file's
    /// length, so that it reads the bytes from there as lost, not the file as a shorter one. The data ends at one place
    /// for every read: a source whose data ends before <see cref="Length"/> gives none from there on, and every byte
    /// before there. A count below 0 or above the length of <paramref name="buffer"/> breaks this contract: the reader's
    /// operation that met it — opening the document, or reading one of its objects — throws
    /// <see cref="InvalidOperationException"/>.
    /// </para>
    /// <para>
    /// A source whose data ends at different places for different reads — a file another process cuts while it is open,
    /// which <see cref="FromFile"/> does not prevent outside Windows — breaks it too: the reader still ends every read and
    /// every search, but what it serves of the document is then unspecified.
    /// </para>
    /// </remarks>
    public abstract int Read(long offset, Span<byte> buffer);

    /// <summary>Creates a source over bytes already in memory.</summary>
    public static PdfFileSource FromMemory(ReadOnlyMemory<byte> data) => new MemorySource(data);

    /// <summary>Creates a source that reads from a file on demand.</summary>
    /// <remarks>
    /// The file stays open, shared for reading, until the source is disposed of. Another process that cuts it meanwhile,
    /// which nothing prevents outside Windows, breaks what <see cref="Read"/> asks of a source: the reader still ends
    /// every read, but what it serves of the document is then unspecified.
    /// </remarks>
    public static PdfFileSource FromFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return new FileSource(path);
    }

    /// <summary>
    /// Gets the full path of the file the source reads, for a save that must not write over it; null for a source that
    /// reads no file of its own.
    /// </summary>
    internal virtual string? FilePath => null;

    /// <summary>
    /// Gives the shape of the samples that start at <paramref name="offset"/>, where the source makes them as they are read and a
    /// save compresses them (<see cref="SampleRows"/>); null for bytes a save copies as they are.
    /// </summary>
    internal virtual SampleRows? SamplesAt(long offset) => null;

    /// <summary>
    /// Creates a source over a stream that holds a whole file: from its start when it can seek, whatever its position,
    /// and from where it stands when it cannot.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A <see cref="MemoryStream"/> itself — not a type derived from one — that exposes its buffer is read in that
    /// buffer, from its origin to its length, without a copy: it must neither change nor grow while the source is read.
    /// Any other stream is copied into memory, a seekable one included; callers that care about memory should hand the
    /// reader a file path instead. A derived <see cref="MemoryStream"/> is copied because it may lend its buffer again
    /// once disposed, as a pooled one does.
    /// </para>
    /// <para>The stream's position afterward is unspecified, and the stream is not disposed of.</para>
    /// </remarks>
    public static PdfFileSource FromStream(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (TryLendBuffer(stream) is { } lent)
        {
            return lent;
        }

        using var buffer = new MemoryStream(CopyCapacity(stream));
        stream.CopyTo(buffer);
        return new MemorySource(buffer.GetBuffer().AsMemory(0, (int)buffer.Length));
    }

    /// <summary>
    /// Reads a stream as <see cref="FromStream"/> does, but through its asynchronous reads alone: a stream that refuses
    /// synchronous reads, such as an ASP.NET Core request body, is copied all the same (ADR 61).
    /// </summary>
    /// <param name="stream">The stream that holds the file.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>A source over the bytes in memory.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    internal static async ValueTask<PdfFileSource> FromStreamAsync(Stream stream, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (TryLendBuffer(stream) is { } lent)
        {
            return lent;
        }

        using var buffer = new MemoryStream(CopyCapacity(stream));
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        return new MemorySource(buffer.GetBuffer().AsMemory(0, (int)buffer.Length));
    }

    /// <summary>
    /// Gives a source over the buffer of a <see cref="MemoryStream"/> itself that exposes it, read where it is; null for any
    /// other stream, which is copied.
    /// </summary>
    private static MemorySource? TryLendBuffer(Stream stream) =>
        stream.GetType() == typeof(MemoryStream) && ((MemoryStream)stream).TryGetBuffer(out var segment)
            ? new MemorySource(segment.AsMemory())
            : null;

    /// <summary>
    /// Rewinds a seekable stream and gives the capacity its copy starts with: its length, or 0 for a stream that cannot seek
    /// or whose length no array holds.
    /// </summary>
    /// <remarks>
    /// A file's offsets count from its first byte: a seekable stream is the file from its start, whatever was read of it
    /// before, as a type sniffed from its first bytes and not rewound. It says how long it is, and is copied into an array
    /// that long, rather than into one grown by doubling, which the document would keep at up to twice the file; a length
    /// past what an array holds is left to the copy to refuse.
    /// </remarks>
    private static int CopyCapacity(Stream stream)
    {
        if (!stream.CanSeek)
        {
            return 0;
        }

        stream.Position = 0;
        return stream.Length <= Array.MaxLength ? (int)stream.Length : 0;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases resources held by the source.</summary>
    protected virtual void Dispose(bool disposing)
    {
    }

    /// <summary>
    /// Hands out the bytes at <paramref name="offset"/> directly, when the source holds them in memory.
    /// </summary>
    /// <remarks>
    /// A source backed by memory serves a window without copying anything; one backed by a file cannot,
    /// and says so, which is why this is asked of the source rather than decided by testing its type.
    /// </remarks>
    private protected virtual bool TryGetMemory(long offset, int length, out ReadOnlyMemory<byte> memory)
    {
        memory = default;
        return false;
    }

    /// <summary>
    /// Lends the <paramref name="length"/> bytes at <paramref name="offset"/> where the source holds them, without a copy;
    /// false for a source that reads them from a file, or bytes it does not hold.
    /// </summary>
    internal bool TryLend(long offset, int length, out ReadOnlyMemory<byte> memory)
    {
        if (offset < 0 || length < 0 || offset > Length - length)
        {
            memory = default;
            return false;
        }

        return TryGetMemory(offset, length, out memory);
    }

    /// <summary>
    /// Reads into <paramref name="buffer"/> from <paramref name="offset"/> as far as the source's data goes, and returns the
    /// count read: <see cref="Read"/> is asked again for what a read left, from where it stopped, until the buffer is full
    /// or a read gives none, which ends the data there (#52).
    /// </summary>
    /// <remarks>
    /// Each read that goes on fills at least one more byte of <paramref name="buffer"/>, so the reads end by its length.
    /// </remarks>
    /// <exception cref="InvalidOperationException">A read returned a count below 0 or above what it was asked for.</exception>
    internal int Fill(long offset, Span<byte> buffer)
    {
        var filled = 0;

        while (filled < buffer.Length)
        {
            var read = Read(offset + filled, buffer[filled..]);

            if (read == 0)
            {
                break;
            }

            if ((uint)read > (uint)(buffer.Length - filled))
            {
                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{GetType().Name}.Read returned {read} for a read of {buffer.Length - filled} bytes at {offset + filled}; a source returns from 0 to the bytes asked."));
            }

            filled += read;
        }

        return filled;
    }

    /// <summary>
    /// Returns a view of <paramref name="length"/> bytes at <paramref name="offset"/>, clamped to the file, and shorter where
    /// the source's data ends (<see cref="Fill"/>).
    /// The window must be disposed; for a file-backed source it holds a pooled buffer.
    /// </summary>
    internal PdfWindow GetWindow(long offset, int length)
    {
        if (offset < 0 || offset >= Length || length <= 0)
        {
            return PdfWindow.Empty;
        }

        var available = (int)Math.Min(length, Length - offset);

        if (TryGetMemory(offset, available, out var memory))
        {
            return new PdfWindow(memory, offset, rented: null);
        }

        var buffer = ArrayPool<byte>.Shared.Rent(available);
        var read = Fill(offset, buffer.AsSpan(0, available));
        return new PdfWindow(buffer.AsMemory(0, read), offset, buffer);
    }

    private sealed class MemorySource(ReadOnlyMemory<byte> data) : PdfFileSource
    {
        public override long Length => data.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            if (offset < 0 || offset >= data.Length)
            {
                return 0;
            }

            var slice = data.Span[(int)offset..];
            var count = Math.Min(slice.Length, buffer.Length);
            slice[..count].CopyTo(buffer);
            return count;
        }

        private protected override bool TryGetMemory(long offset, int length, out ReadOnlyMemory<byte> memory)
        {
            memory = data.Slice((int)offset, length);
            return true;
        }
    }

    private sealed class FileSource : PdfFileSource
    {
        private readonly SafeFileHandle _handle;

        public FileSource(string path)
        {
            _handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.RandomAccess);
            Length = RandomAccess.GetLength(_handle);
            FilePath = Path.GetFullPath(path);
        }

        public override long Length { get; }

        internal override string FilePath { get; }

        public override int Read(long offset, Span<byte> buffer)
        {
            if (offset < 0 || offset >= Length)
            {
                return 0;
            }

            var total = 0;

            while (total < buffer.Length)
            {
                var read = RandomAccess.Read(_handle, buffer[total..], offset + total);
                if (read == 0)
                {
                    break;
                }

                total += read;
            }

            return total;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _handle.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
